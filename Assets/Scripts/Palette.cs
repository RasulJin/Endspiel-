using Jam.Core;
using UnityEngine;

namespace Jam
{
    // The colours, taken from AshenGambit's dusk courtyard (the user's reference): plum shade, amber fire.
    public static class Palette
    {
        public static Color Hex(string hex) => ColorUtility.TryParseHtmlString(hex, out var c) ? c : Color.magenta;
        // A colour of the level's [theme], or the fallback.
        public static Color Theme(LevelMap map, string key, string fallback) => Hex(map.Theme.TryGetValue(key, out var v) ? v : fallback);
        public static readonly Color Fog = Hex("#5A3E4A"), Candle = Hex("#FF9A4A"), Dusk = Hex("#F2B45A");
        public static readonly Color AmbientSky = Hex("#6E4552"), AmbientEquator = Hex("#4A3550"), AmbientGround = Hex("#2A1E2A");
        public static readonly Color Floor = Hex("#3A2A30"), Wall = Hex("#4A3A48"), TableWood = Hex("#4A2E22"), Map = Hex("#C9B48E");
    }
}
