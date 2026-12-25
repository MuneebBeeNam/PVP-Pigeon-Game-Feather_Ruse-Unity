using System;
using UnityEngine;

/// <summary>Every playable map. To add one: build a scene with a MapRoot, add it to the build, list it here.</summary>
[CreateAssetMenu(menuName = "Feather Ruse/Map Catalog")]
public class MapCatalog : ScriptableObject
{
    [Serializable]
    public class Map
    {
        public string displayName;
        public string sceneName;
    }

    public Map[] maps = Array.Empty<Map>();
}
