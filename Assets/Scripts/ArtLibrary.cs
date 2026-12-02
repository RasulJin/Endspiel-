using System.Linq;
using UnityEngine;

namespace Jam
{
    // Every model the game places, by name (Resources/ArtLibrary.asset, filled by Jam.Editor.ArtLibrarySync from the FBX in
    // Assets/Art/Props and Assets/Art/Figures), so the game can build levels at runtime.
    public class ArtLibrary : ScriptableObject
    {
        public GameObject[] models = new GameObject[0];
        static ArtLibrary loaded;

        public static ArtLibrary Load() => loaded != null ? loaded : loaded = Resources.Load<ArtLibrary>("ArtLibrary");
        public GameObject Get(string name) => models.FirstOrDefault(m => m != null && m.name == name);
    }
}
