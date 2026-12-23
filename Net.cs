using System.Collections;
using Bolt;
using HarmonyLib;
using RedLoader;
using SonsSdk.Networking;
using UdpKit;

namespace Minimap;

// Multiplayer: what one player uncovers, everybody sees. A client sends the 512 m blocks of fog it added to; the host
// merges them (OR: order and repeats do not matter) and passes the block on. A client keeps sending a block until the
// host's copy has everything in it. Waypoints are passed on the same way. Alone, nothing is sent.
// A packet is one raw UDP datagram that is never sent again when lost: the hello is retried until the host's whole
// answer (ended by a "done" with its count) arrived, and a waypoint or marker change is sent twice.
public class Net : Packets.NetEvent
{
    const byte FogMsg = 1, HelloMsg = 2, WaypointMsg = 3, PlaceMsg = 4, DoneMsg = 5;
    const int Retries = 5, PerFrame = 25;
    const float RetryAfter = 2, Again = 0.3f;
    public static readonly Net Event = new();
    public override string Id => "Minimap_Net";

    static readonly HashSet<int> _changed = new(), _unconfirmed = new();
    public static int Sent, Got, Learnt;
    static float _next, _resend;

    public static void Changed(int block)
    {
        if (!Core.Online) return;
        _changed.Add(block);
        if (Core.Client) _unconfirmed.Add(block);
    }

    // Client, on joining: ask for the map, the waypoints and the markers, and ask again every couple of seconds (a few
    // times) while nothing comes and the host's whole answer isn't in.
    static int _asks, _got;
    static bool _done, _asking;
    static float _heard;

    public static void Hello()
    {
        if (!Core.Online || !Core.Client) return;
        _asks = 0;
        _done = false;
        SendHello();
        if (!_asking) Retry().RunCoro();
    }

    static void SendHello()
    {
        _asks++;
        _got = 0;
        _heard = Time.unscaledTime;
        var p = Event.NewPacket(4, GlobalTargets.OnlyServer);
        p.Packet.WriteByte(HelloMsg);
        Event.Send(p);
        if (Waypoints.Has) SendWaypoint(true, Waypoints.Mine);
    }

    // An answer still arriving (something heard in the last couple of seconds) is waited for; 30 checks at most.
    static IEnumerator Retry()
    {
        _asking = true;
        for (var i = 0; i < 30 && !_done && _asks < Retries; i++)
        {
            yield return new WaitForSecondsRealtime(RetryAfter);
            if (_done || !Core.InGame || !Core.Client) break;
            if (Time.unscaledTime - _heard < RetryAfter) continue;
            Core.Log("no full map from the host yet, asking again");
            SendHello();
        }
        _asking = false;
    }

    // Host: the answer to one hello, to that player only, a few packets per frame (a burst in one frame loses some),
    // then the count. One answer per player at a time.
    static readonly HashSet<uint> _answering = new();

    static IEnumerator Answer(BoltConnection to)
    {
        var id = to.ConnectionId;
        if (!_answering.Add(id)) yield break;
        var sent = 0;
        for (var b = 0; b < Fog.Blocks; b++)
        {
            if (!Core.InGame || !Fog.Ready) break;
            if (Fog.Empty(b)) continue;
            SendFog(b, GlobalTargets.Others, to);
            if (++sent % PerFrame == 0) yield return null;
        }
        var ways = new List<(ulong, Vector3)>();
        if (Waypoints.Has) ways.Add((Core.Me, Waypoints.Mine));
        foreach (var (wid, w) in Waypoints.Others) ways.Add((wid, w));
        foreach (var (wid, w) in ways)
        {
            Waypoint(wid, true, w, GlobalTargets.Others, to);
            if (++sent % PerFrame == 0) yield return null;
        }
        foreach (var pl in Places.All.ToList())
        {
            if (!Core.InGame) break;
            PlaceTo(pl, true, GlobalTargets.Others, to);
            if (++sent % PerFrame == 0) yield return null;
        }
        _answering.Remove(id);
        if (!Core.InGame) yield break;
        var p = Event.NewPacket(5, to);
        p.Packet.WriteByte(DoneMsg);
        p.Packet.WriteInt(sent);
        Event.Send(p);
        Core.Log($"a player joined: sent them the map ({sent} packets)");
    }

    // Every two seconds at most, and only when something changed.
    public static void Tick()
    {
        if (!Core.Online || !Fog.Ready) return;
        var now = Time.unscaledTime;
        if (now < _next) return;
        _next = now + 2;
        if (Core.Client && now >= _resend)
        {
            _resend = now + 6;
            foreach (var b in _unconfirmed) _changed.Add(b);
        }
        var n = 0;
        foreach (var b in _changed.ToList())
        {
            if (n++ >= 8) break;
            _changed.Remove(b);
            SendFog(b, Core.Client ? GlobalTargets.OnlyServer : GlobalTargets.Others);
        }
    }

    static void SendFog(int block, GlobalTargets to, BoltConnection conn = null)
    {
        var data = Fog.BlockData(block);
        if (data == null) return;
        Sent++;
        var p = conn != null ? Event.NewPacket(4 + Fog.BlockBytes, conn) : Event.NewPacket(4 + Fog.BlockBytes, to);
        p.Packet.WriteByte(FogMsg);
        p.Packet.WriteUShort((ushort)block);
        for (var i = 0; i < data.Length; i++) p.Packet.WriteByte(data[i]);
        Event.Send(p);
    }

    static GlobalTargets Out => Core.Client ? GlobalTargets.OnlyServer : GlobalTargets.Others;

    public static void SendWaypoint(bool on, Vector3 at)
    {
        if (!Core.Online) return;
        Waypoint(Core.Me, on, at, Out);
        WaypointAgain(Core.Me).RunCoro();
    }

    // The same waypoint again a moment later, as it is then (set, moved or cleared), in case the first was lost.
    static IEnumerator WaypointAgain(ulong id)
    {
        yield return new WaitForSecondsRealtime(Again);
        if (!Core.InGame || !Core.Online) yield break;
        var mine = id == Core.Me;
        var on = mine ? Waypoints.Has : Waypoints.Others.ContainsKey(id);
        var at = !on ? default : mine ? Waypoints.Mine : Waypoints.Others[id];
        Waypoint(id, on, at, Out);
    }

    static void Waypoint(ulong id, bool on, Vector3 at, GlobalTargets to, BoltConnection conn = null)
    {
        var p = conn != null ? Event.NewPacket(24, conn) : Event.NewPacket(24, to);
        p.Packet.WriteByte(WaypointMsg);
        p.Packet.WriteULong(id);
        p.Packet.WriteBool(on);
        p.Packet.WriteFloat(at.x);
        p.Packet.WriteFloat(at.y);
        p.Packet.WriteFloat(at.z);
        Event.Send(p);
    }

    // A team marker added or changed (on) or removed: a client tells the host, the host tells everyone.
    public static void SendPlace(Place pl, bool on)
    {
        if (!Core.Online) return;
        PlaceTo(pl, on, Out);
        PlaceAgain(pl).RunCoro();
    }

    // The same marker again a moment later, as it is then (added, edited or removed), in case the first was lost.
    static IEnumerator PlaceAgain(Place pl)
    {
        yield return new WaitForSecondsRealtime(Again);
        if (!Core.InGame || !Core.Online) yield break;
        var now = Places.Find(pl.Id);
        PlaceTo(now ?? pl, now != null, Out);
    }

    static void PlaceTo(Place pl, bool on, GlobalTargets to, BoltConnection conn = null)
    {
        var name = System.Text.Encoding.UTF8.GetBytes(Places.Clean(pl.Name));
        if (name.Length > 96) Array.Resize(ref name, 96);
        var p = conn != null ? Event.NewPacket(32 + name.Length, conn) : Event.NewPacket(32 + name.Length, to);
        p.Packet.WriteByte(PlaceMsg);
        p.Packet.WriteBool(on);
        p.Packet.WriteUInt(pl.Id);
        p.Packet.WriteByte((byte)name.Length);
        for (var i = 0; i < name.Length; i++) p.Packet.WriteByte(name[i]);
        p.Packet.WriteByte((byte)pl.Col);
        p.Packet.WriteByte((byte)pl.Icon);
        p.Packet.WriteFloat(pl.Pos.x);
        p.Packet.WriteFloat(pl.Pos.y);
        p.Packet.WriteFloat(pl.Pos.z);
        Event.Send(p);
    }

    public override void Read(UdpPacket packet, BoltConnection from)
    {
        if (!Core.InGame || !Fog.Ready) return;
        try { Handle(packet, from); }
        catch (Exception e) { Core.Err(e); }
    }

    static readonly byte[] _buf = new byte[Fog.BlockBytes];

    static void Handle(UdpPacket packet, BoltConnection from)
    {
        var msg = packet.ReadByte();
        if (Core.Client && msg != DoneMsg)
        {
            _got++;
            _heard = Time.unscaledTime;
        }
        if (msg == FogMsg)
        {
            int block = packet.ReadUShort();
            for (var i = 0; i < _buf.Length; i++) _buf[i] = packet.ReadByte();
            var learnt = Fog.Merge(block, _buf);
            Got++;
            if (learnt) Learnt++;
            if (Core.Client)
            {
                // The host's copy has everything we found there: no need to send it again.
                if (Fog.Covered(block, _buf)) _unconfirmed.Remove(block);
            }
            else
            {
                // The host passes the merged block to everyone, including the sender, as confirmation.
                _changed.Remove(block);
                SendFog(block, GlobalTargets.Others);
            }
            if (learnt) FullMap.Dirty();
        }
        else if (msg == HelloMsg && !Core.Client)
        {
            // A player joined: they get every block that has anything in it, every waypoint and every marker.
            if (from != null) Answer(from).RunCoro();
        }
        else if (msg == DoneMsg && Core.Client)
        {
            var n = packet.ReadInt();
            Core.Log($"map from the host: {_got}/{n} packets");
            // Every packet may be lost on its own: only a complete answer ends the asking; else ask again now.
            if (_got >= n) _done = true;
            else if (_asks < Retries) SendHello();
        }
        else if (msg == PlaceMsg)
        {
            var on = packet.ReadBool();
            var pl = new Place { Id = packet.ReadUInt() };
            var len = packet.ReadByte();
            var bytes = new byte[len];
            for (var i = 0; i < len; i++) bytes[i] = packet.ReadByte();
            pl.Name = System.Text.Encoding.UTF8.GetString(bytes);
            pl.Col = packet.ReadByte();
            pl.Icon = packet.ReadByte();
            pl.Pos = new Vector3(packet.ReadFloat(), packet.ReadFloat(), packet.ReadFloat());
            Places.Heard(pl, on);
            // (The sender sends it twice; each copy is passed on, so a copy lost on either leg is covered.)
            if (!Core.Client) PlaceTo(pl, on, GlobalTargets.Others);
        }
        else if (msg == WaypointMsg)
        {
            var id = packet.ReadULong();
            var on = packet.ReadBool();
            var at = new Vector3(packet.ReadFloat(), packet.ReadFloat(), packet.ReadFloat());
            Waypoints.Heard(id, on, at);
            if (!Core.Client) Waypoint(id, on, at, GlobalTargets.Others);
        }
    }
}

// Bolt reports some SonsSdk packets as lost (they are raw, so Bolt has no record of them) and then throws a
// NullReferenceException in EventChannel.Lost for each. The lost "packet" is null for them; skip those.
[HarmonyPatch(typeof(BoltConnection), "PacketLost")]
static class SdkPacketLostFix
{
    static bool Prefix(Bolt.Packet packet) => packet != null;
}
