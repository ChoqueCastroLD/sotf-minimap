using System.Collections;
using System.Reflection;
using UnityEngine;

namespace Minimap;

// Several screens of the title menu are drawn anew (the custom game's settings, the save lists, the mod list), but
// one is in hand at a time: going to another puts the state of the one left aside, and coming back takes it out again,
// so a screen built once keeps working however the player goes between them.
public static partial class Options
{
    static readonly Dictionary<IntPtr, (GameObject panel, Dictionary<FieldInfo, object> state)> Stashed = new();
    static FieldInfo[] _stateFields;

    // Everything of these screens kept in this class, but the fonts and pictures shared by all, fixed tables and this itself.
    static FieldInfo[] StateFields => _stateFields ??= typeof(Options)
        .GetFields(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public)
        .Where(f => !f.IsLiteral && !(f.IsInitOnly && f.FieldType.IsArray) && f.Name is not (nameof(Stashed) or nameof(_stateFields) or nameof(_regular) or nameof(Modals)) && !typeof(Texture).IsAssignableFrom(f.FieldType) && !typeof(Color).IsAssignableFrom(f.FieldType))
        .ToArray();

    // Before another screen is taken in hand: the one in hand is put aside. True when p was drawn before and is
    // in hand again (then only faded in again).
    static bool Switch(GameObject p)
    {
        foreach (var k in Stashed.Where(e => !e.Value.panel).Select(e => e.Key).ToList()) Stashed.Remove(k);
        if (_panel && _ui && _panel.Pointer != p.Pointer)
        {
            var s = new Dictionary<FieldInfo, object>();
            foreach (var f in StateFields)
            {
                var v = f.GetValue(null);
                s[f] = f.IsInitOnly && v is IEnumerable e and not string ? e.Cast<object>().ToList() : v;
            }
            Stashed[_panel.Pointer] = (_panel, s);
        }
        if (!Stashed.Remove(p.Pointer, out var back)) return false;
        foreach (var (f, v) in back.state)
        {
            if (!f.IsInitOnly)
            {
                f.SetValue(null, v);
                continue;
            }
            var c = f.GetValue(null);
            if (c == null || v is not List<object> items) continue;
            c.GetType().GetMethod("Clear")!.Invoke(c, null);
            if (c is IDictionary d)
                foreach (var o in items)
                {
                    var t = o.GetType();
                    d[t.GetProperty("Key")!.GetValue(o)!] = t.GetProperty("Value")!.GetValue(o);
                }
            else
            {
                var add = c.GetType().GetMethod("Add")!;
                foreach (var o in items) add.Invoke(c, new[] { o });
            }
        }
        if (!_ui) return false;
        Rows.RemoveAll(r => !r.Rt);
        return true;
    }
}
