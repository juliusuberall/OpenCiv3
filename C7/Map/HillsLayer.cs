using System.Collections.Generic;
using System.Linq;
using C7.UIElements;
using C7GameData;
using Godot;
using static C7GameData.TileRandom;

namespace C7.Map;

public class HillsLayer : LooseLayer {
	public static readonly Vector2 mountainSize = new Vector2(128, 88);
	public static readonly Vector2 volcanoSize = new Vector2(128, 88);  //same as mountain
	public static readonly Vector2 hillsSize = new Vector2(128, 72);

	// The art of one kind of hilly terrain. The textures have the keys of the texture config, e.g. "desert".
	private record HillyArt(Vector2 Size, Vector2 Offset, Dictionary<string, ImageTexture> Textures);

	private static readonly string[] artVariants = {
		"base", "forest", "jungle",
		"plains", "desert", "tundra", "marsh",
		"plains_forest", "desert_forest", "tundra_forest",
	};

	private readonly HillyArt mountainArt;
	private readonly HillyArt hillsArt;
	private readonly HillyArt volcanoArt;
	private readonly ImageTexture snowMountainTexture;

	public HillsLayer() {
		mountainArt = LoadArt("terrain.mountain", mountainSize, new Vector2(0, -12));
		hillsArt = LoadArt("terrain.hill", hillsSize, new Vector2(0, -4));
		volcanoArt = LoadArt("terrain.volcano", volcanoSize, new Vector2(0, -12));
		snowMountainTexture = TextureLoader.Load("terrain.mountain.snow");
	}

	private static HillyArt LoadArt(string configKey, Vector2 size, Vector2 offset) {
		return new HillyArt(size, offset, artVariants.ToDictionary(v => v, v => TextureLoader.Load($"{configKey}.{v}")));
	}

	public override void drawObject(LooseView looseView, GameData gameData, Tile tile, Vector2 tileCenter) {
		if (!tile.overlayTerrainType.isHilly()) return;
		if (CleanMapSettings.IsHiding(CleanMapToggle.HideMountains) && (tile.IsMountains() || tile.IsVolcano())) return;
		if (CleanMapSettings.IsHiding(CleanMapToggle.HideHills) && tile.IsHills()) return;

		HillyArt art = tile.IsMountains() ? mountainArt : tile.IsHills() ? hillsArt : volcanoArt;
		ImageTexture texture = tile.IsMountains() && tile.isSnowCapped
			? snowMountainTexture
			: art.Textures[GetArtVariant(tile)];

		// The index of the sprite in the sheet depends on the hills next to this one.
		int pcxIndex = GetMountainIndex(tile);
		int row = pcxIndex / 4;
		int column = pcxIndex % 4;

		Rect2 textureRectangle = new Rect2(column * art.Size.X, row * art.Size.Y, art.Size);
		Rect2 screenTarget = new Rect2(tileCenter - (float)0.5 * art.Size + art.Offset, art.Size);
		looseView.DrawTextureRectRegion(texture, screenTarget, textureRectangle);
	}

	// Returns which of the art variants matches the vegetation and the climate around the tile.
	private string GetArtVariant(Tile tile) {
		TerrainType dominantVegetation = DominantVegetationForHillyTile(tile);
		if (dominantVegetation.isJungle()) {
			return "jungle";
		}

		string climate = GetClimate(tile);
		if (dominantVegetation.isForest()) {
			// There is no variant for marsh, because a tile next to a marsh never has forest on all sides.
			return climate == "grassland" ? "forest" : climate + "_forest";
		}
		return climate == "grassland" ? "base" : climate;
	}

	// The climate is the base terrain, except for grassland with a marsh across one of the four tile edges.
	private static string GetClimate(Tile tile) {
		return tile.baseTerrainType.Key switch {
			"plains" => "plains",
			"desert" or "flood plain" => "desert",
			"tundra" => "tundra",
			"grassland" when tile.GetEdgeNeighbors().Any(t => t.HasMarsh()) => "marsh",
			_ => "grassland",
		};
	}

	private TerrainType DominantVegetationForHillyTile(Tile center) {
		if (CleanMapSettings.IsHiding(CleanMapToggle.HideForestsJungles)) {
			return TerrainType.NONE;
		}
		return GetDominantVegetationNearHillyTile(center);
	}

	private TerrainType GetDominantVegetationNearHillyTile(Tile center) {
		TerrainType northeastType = center.neighbors[TileDirection.NORTHEAST].overlayTerrainType;
		TerrainType northwestType = center.neighbors[TileDirection.NORTHWEST].overlayTerrainType;
		TerrainType southeastType = center.neighbors[TileDirection.SOUTHEAST].overlayTerrainType;
		TerrainType southwestType = center.neighbors[TileDirection.SOUTHWEST].overlayTerrainType;

		TerrainType[] neighborTerrains = { northeastType, northwestType, southeastType, southwestType };

		int hills = 0;
		int forests = 0;
		int jungles = 0;
		//These references are so we can return the appropriate type, and because we don't have a good way
		//to grab them directly at this point in time.
		TerrainType forest = null;
		TerrainType jungle = null;
		foreach (TerrainType type in neighborTerrains) {
			if (type.isHilly()) {
				hills++;
			} else if (type.isForest()) {
				forests++;
				forest = type;
			} else if (type.isJungle()) {
				jungles++;
				jungle = type;
			}
		}

		//some surrounding tiles are neither forested nor hilly
		if (hills + forests + jungles < 4) {
			return TerrainType.NONE;
		}

		//all hills
		if (forests == 0 && jungles == 0) {
			return TerrainType.NONE;
		}
		if (forests > jungles) {
			return forest;
		}
		if (jungles > forests) {
			return jungle;
		}

		//If we get here, it's a tie between forest and jungle. Choose one randomly.
		if (GetRandomInt(center.Id, gameSeed, 2, 0x7d4) > 0) {
			return forest;
		}
		return jungle;
	}

	private int GetMountainIndex(Tile tile) {
		int index = 0;

		if (HasVirtualHillConnection(tile, TileDirection.NORTHWEST, gameSeed)) {
			index++;
		}

		if (HasVirtualHillConnection(tile, TileDirection.NORTHEAST, gameSeed)) {
			index += 2;
		}

		if (HasVirtualHillConnection(tile, TileDirection.SOUTHWEST, gameSeed)) {
			index += 4;
		}

		if (HasVirtualHillConnection(tile, TileDirection.SOUTHEAST, gameSeed)) {
			index += 8;
		}
		return index;
	}
}
