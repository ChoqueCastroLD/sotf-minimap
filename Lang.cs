using UnityEngine.Localization.Settings;

namespace Minimap;

// Every word the mod shows, in the player's own game language (English when the game's language is not here).
static class Lang
{
    public const int Hint = 0;

    static readonly Dictionary<string, string[]> Packs = new()
    {
        ["en"] = new[] { "Click: waypoint   Right click: remove   Drag: move   Wheel: zoom" },
        ["es"] = new[] { "Clic: punto de ruta   Clic derecho: quitar   Arrastrar: mover   Rueda: zoom" },
        ["de"] = new[] { "Klick: Wegpunkt   Rechtsklick: entfernen   Ziehen: bewegen   Mausrad: Zoom" },
        ["fr"] = new[] { "Clic : repère   Clic droit : retirer   Glisser : déplacer   Molette : zoom" },
        ["it"] = new[] { "Clic: punto di riferimento   Clic destro: rimuovi   Trascina: sposta   Rotella: zoom" },
        ["pt"] = new[] { "Clique: ponto de rota   Clique direito: remover   Arrastar: mover   Roda: zoom" },
        ["ru"] = new[] { "Клик: метка   Правый клик: убрать   Перетащить: сдвинуть   Колесо: масштаб" },
        ["pl"] = new[] { "Klik: punkt   Prawy klik: usuń   Przeciągnij: przesuń   Kółko: powiększenie" },
        ["ja"] = new[] { "クリック: ウェイポイント   右クリック: 削除   ドラッグ: 移動   ホイール: ズーム" },
        ["ko"] = new[] { "클릭: 웨이포인트   우클릭: 제거   드래그: 이동   휠: 확대/축소" },
        ["zh"] = new[] { "点击：路径点   右键：移除   拖动：移动   滚轮：缩放" },
        ["zh-Hant"] = new[] { "點擊：路徑點   右鍵：移除   拖曳：移動   滾輪：縮放" },
        ["tr"] = new[] { "Tıkla: yol noktası   Sağ tık: kaldır   Sürükle: kaydır   Tekerlek: yakınlaştır" },
        ["cs"] = new[] { "Klik: bod trasy   Pravý klik: odebrat   Tažení: posun   Kolečko: zoom" },
        ["sv"] = new[] { "Klick: vägpunkt   Högerklick: ta bort   Dra: flytta   Hjul: zoom" },
        ["fi"] = new[] { "Napsautus: reittipiste   Oikea napsautus: poista   Vedä: siirrä   Rulla: zoomaa" },
    };

    static string[] _cached;
    static string _cachedCode;

    public static string[] Current
    {
        get
        {
            string code;
            try { code = LocalizationSettings.SelectedLocale?.Identifier.Code ?? "en"; }
            catch { code = "en"; }
            if (code == _cachedCode && _cached != null) return _cached;
            _cachedCode = code;
            var key = code.StartsWith("zh") && (code.Contains("Hant") || code.EndsWith("TW") || code.EndsWith("HK")) ? "zh-Hant" : code.Split('-')[0];
            return _cached = Packs.TryGetValue(code, out var p) || Packs.TryGetValue(key, out p) ? p : Packs["en"];
        }
    }

    public static string T(int i)
    {
        var p = Current;
        return i < p.Length ? p[i] : Packs["en"][i];
    }
}
