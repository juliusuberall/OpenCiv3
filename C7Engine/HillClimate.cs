namespace C7Engine {
	using System.Collections.Generic;
	using System.Linq;
	using C7GameData;

	// Hills, mountains and volcanoes take the climate of the land around them,
	// so that the ground under a desert mountain is desert and not grassland.
	public static class HillClimate {
		// How far away from a hilly tile we look for flat land.
		private const int MAX_RINGS = 6;

		// The possible climates. In a tie the first one wins.
		private static readonly string[] climates = { "desert", "tundra", "plains", "grassland" };

		// Sets the base terrain of all hilly tiles in the map. Hilly tiles
		// without flat land nearby keep the base terrain they have.
		public static void AssignClimates(GameMap map, List<TerrainType> terrainTypes) {
			TerrainType grassland = terrainTypes.Find(x => x.Key == "grassland");
			List<Tile> hillyTiles = map.tiles.FindAll(t => t.overlayTerrainType.isHilly());

			foreach (Tile hill in hillyTiles) {
				string climate = FindSurroundingClimate(hill);
				if (climate != null) {
					hill.baseTerrainType = terrainTypes.Find(x => x.Key == climate);
				}
			}

			SeparateTundraFromDesertAndPlains(hillyTiles, grassland);
			FixCornersWithFourTerrains(map, grassland);
			map.hasHillClimates = true;
		}

		// Older versions put grassland under every hilly tile. If that is the
		// case in a loaded map, this assigns the climates and updates the
		// ground textures that are affected.
		//
		// This leaves the maps alone that have their climates already, which
		// includes everything imported from Civ3.
		public static void UpgradeOldMap(GameMap map, List<TerrainType> terrainTypes) {
			bool allOnGrassland = map.tiles.All(t => !t.overlayTerrainType.isHilly() || Climate(t) == "grassland");
			if (map.hasHillClimates || !allOnGrassland) {
				return;
			}
			AssignClimates(map, terrainTypes);

			// A ground texture shows the four tiles that meet in a corner. The
			// corners with a changed hill are never all water, so the random
			// water textures stay as they are and we don't need a Random.
			List<Tile> changedTextures = map.tiles.FindAll(t =>
				GetCorner(t).Any(x => x.overlayTerrainType.isHilly() && Climate(x) != "grassland"));
			TerrainTextureFiles.AssignTextureDetails(null, terrainTypes, changedTextures);
		}

		// Returns the most common climate in the nearest ring of tiles that has
		// any flat land, or null if there is none.
		private static string FindSurroundingClimate(Tile hill) {
			List<Tile> ring = new() { hill };
			HashSet<Tile> visited = new() { hill, Tile.NONE };

			for (int i = 0; i < MAX_RINGS; i++) {
				// HashSet.Add is false for tiles that we have seen before.
				ring = ring.SelectMany(t => t.neighbors.Values).Where(visited.Add).ToList();

				List<string> votes = ring.Where(t => t.IsFlatLand()).Select(Climate).ToList();
				if (votes.Count > 0) {
					return climates.MaxBy(climate => votes.Count(vote => vote == climate));
				}
			}
			return null;
		}

		// There are no ground textures with tundra next to desert or plains, so
		// put grassland in between.
		private static void SeparateTundraFromDesertAndPlains(List<Tile> hillyTiles, TerrainType grassland) {
			foreach (Tile hill in hillyTiles) {
				List<string> around = hill.neighbors.Values.Select(Climate).ToList();

				bool conflict = Climate(hill) switch {
					"tundra" => around.Contains("desert") || around.Contains("plains"),
					"desert" or "plains" => around.Contains("tundra"),
					_ => false,
				};
				if (conflict) {
					hill.baseTerrainType = grassland;
				}
			}
		}

		// There are also no ground textures for desert, plains, grassland and
		// coast in a single corner, so turn a hill of such a corner into
		// grassland. That can create the same problem in a corner next to it,
		// so repeat this until there is nothing left to change.
		private static void FixCornersWithFourTerrains(GameMap map, TerrainType grassland) {
			bool changed = true;
			while (changed) {
				changed = false;
				foreach (Tile tile in map.tiles) {
					Tile[] corner = GetCorner(tile);
					if (!HasFourTerrains(corner)) {
						continue;
					}

					List<Tile> hills = corner.Where(t => t.overlayTerrainType.isHilly()).ToList();
					Tile hill = hills.Find(t => Climate(t) == "plains") ?? hills.Find(t => Climate(t) == "desert");
					if (hill != null) {
						hill.baseTerrainType = grassland;
						changed = true;
					}
				}
			}
		}

		// Whether desert, plains, grassland and water meet in a corner. Beyond
		// the edge of the map there is water.
		private static bool HasFourTerrains(Tile[] corner) {
			List<string> terrains = corner.Select(Climate).ToList();
			return terrains.Contains("desert") && terrains.Contains("plains") && terrains.Contains("grassland")
				&& corner.Any(t => t == Tile.NONE || t.IsWater());
		}

		// The four tiles that meet at the top of the given tile. These are the
		// ones that decide about its ground texture.
		private static Tile[] GetCorner(Tile tile) {
			return new[] {
				tile.neighbors[TileDirection.NORTH],
				tile.neighbors[TileDirection.NORTHWEST],
				tile.neighbors[TileDirection.NORTHEAST],
				tile,
			};
		}

		// The base terrain of a tile, with flood plains counted as desert.
		private static string Climate(Tile tile) {
			return tile.baseTerrainType.Key == "flood plain" ? "desert" : tile.baseTerrainType.Key;
		}
	}
}
