using Bolt;
using SonsSdk.Networking;
using UdpKit;

namespace Minimap;

// Multiplayer: what one player uncovers, everybody sees. A client sends the 512 m blocks of fog it added to; the host
// merges them (OR: order and repeats do not matter) and passes the block on. A client keeps sending a block until the
// host's copy has everything in it. Waypoints are passed on the same way. Alone, nothing is sent.
public class Net : Packets.NetEvent
{
    const byte FogMsg = 1, HelloMsg = 2, WaypointMsg = 3, PlaceMsg = 4;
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

    public static void Hello()
    {
        if (!Core.Online || !Core.Client) return;
        var p = Event.NewPacket(4, GlobalTargets.OnlyServer);
        p.Packet.WriteByte(HelloMsg);
        Event.Send(p);
        if (Waypoints.Has) SendWaypoint(true, Waypoints.Mine);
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

    static void SendFog(int block, GlobalTargets to)
    {
        var data = Fog.BlockData(block);
        if (data == null) return;
        Sent++;
        var p = Event.NewPacket(4 + Fog.BlockBytes, to);
        p.Packet.WriteByte(FogMsg);
        p.Packet.WriteUShort((ushort)block);
        for (var i = 0; i < data.Length; i++) p.Packet.WriteByte(data[i]);
        Event.Send(p);
    }

    public static void SendWaypoint(bool on, Vector3 at)
    {
        if (!Core.Online) return;
        Waypoint(Core.Me, on, at, Core.Client ? GlobalTargets.OnlyServer : GlobalTargets.Others);
    }

    static void Waypoint(ulong id, bool on, Vector3 at, GlobalTargets to)
    {
        var p = Event.NewPacket(24, to);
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
        PlaceTo(pl, on, Core.Client ? GlobalTargets.OnlyServer : GlobalTargets.Others);
    }

    static void PlaceTo(Place pl, bool on, GlobalTargets to)
    {
        var name = System.Text.Encoding.UTF8.GetBytes(Places.Clean(pl.Name));
        if (name.Length > 96) Array.Resize(ref name, 96);
        var p = Event.NewPacket(32 + name.Length, to);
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
        try { Handle(packet); }
        catch (Exception e) { Core.Err(e); }
    }

    static readonly byte[] _buf = new byte[Fog.BlockBytes];

    static void Handle(UdpPacket packet)
    {
        var msg = packet.ReadByte();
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
            // A player joined: they get every block that has anything in it, and every waypoint.
            Core.Log("a player joined: sending them the map");
            for (var b = 0; b < Fog.Blocks; b++)
                if (!Fog.Empty(b)) _changed.Add(b);
            if (Waypoints.Has) Waypoint(Core.Me, true, Waypoints.Mine, GlobalTargets.Others);
            foreach (var (id, w) in Waypoints.Others) Waypoint(id, true, w, GlobalTargets.Others);
            foreach (var pl in Places.All) PlaceTo(pl, true, GlobalTargets.Others);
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
