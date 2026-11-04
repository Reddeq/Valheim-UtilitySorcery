using System;
using System.Linq;
using UnityEngine;

namespace ReddeqsUtilitySorcery.Dreams
{
    internal static class DreamArenaGroundTextures
    {
        // Audited terrain_d_array: meadow grass, bare earth, natural rock.
        internal const int GrassSlice = 0, DirtSlice = 3, RockSlice = 4;
        internal static bool IsTerrainArray(string name, int width, int height, int depth)
            => name == "terrain_d_array" && width == 256 && height == 256 && depth == 16;
        internal static bool IsLegacyTile(string name, int width, int height)
            => (name == "grass" || name == "dirt_d") && width == 32 && height == 32
                || name == "rock" && width == 256 && height == 256;
        internal static void Configure(Material ground)
        {
            // Resolve the array through the actual terrain material, not a model texture
            // with a similar name. Sampling albedo does not run or modify Heightmap.
            var array = Resources.FindObjectsOfTypeAll<Material>()
                .Where(m => m && m.name.StartsWith("Heightmap_basematerial", StringComparison.Ordinal) && m.HasProperty("_DiffuseArrayTex"))
                .Select(m => m.GetTexture("_DiffuseArrayTex") as Texture2DArray)
                .FirstOrDefault(t => t && IsTerrainArray(t.name, t.width, t.height, t.depth));
            if (array)
            {
                ground.SetTexture("_TerrainArray", array);
                ground.SetVector("_TerrainLayers", new Vector4(GrassSlice, DirtSlice, RockSlice, 0));
                ground.EnableKeyword("ARENA_TERRAIN_ARRAY");
                ground.SetColor("_GrassTint", Color.white); ground.SetColor("_DirtTint", Color.white);
                ground.SetColor("_RockTint", new Color(.8f, .84f, .83f));
                Debug.Log("[DreamArena] Ground albedo=" + array.name + " slices=0,3,4; no building/model atlas.");
                return;
            }
            ground.DisableKeyword("ARENA_TERRAIN_ARRAY");
            var tiles = Resources.FindObjectsOfTypeAll<Texture2D>().Where(t => t && IsLegacyTile(t.name, t.width, t.height)).ToArray();
            Texture2D Tile(string name) => tiles.FirstOrDefault(t => t.name == name);
            var grass = Tile("grass"); var dirt = Tile("dirt_d"); var rock = Tile("rock");
            // Missing terrain tiles get neutral, tinted white. Never fall back to a
            // building atlas: its UV islands and black unused areas cannot tile as ground.
            ground.SetTexture("_GrassTex", grass ? grass : Texture2D.whiteTexture);
            ground.SetTexture("_DirtTex", dirt ? dirt : Texture2D.whiteTexture);
            ground.SetTexture("_RockTex", rock ? rock : Texture2D.whiteTexture);
            ground.SetColor("_GrassTint", grass ? Color.white : new Color(.48f, .59f, .36f));
            ground.SetColor("_DirtTint", new Color(.65f, .52f, .37f));
            ground.SetColor("_RockTint", new Color(.8f, .84f, .83f));
            Debug.Log("[DreamArena] Ground uses audited legacy terrain tiles; grass=" + (grass ? grass.name : "tinted white")
                + " dirt=" + (dirt ? dirt.name : "tinted white") + " rock=" + (rock ? rock.name : "tinted white"));
        }
    }
}
