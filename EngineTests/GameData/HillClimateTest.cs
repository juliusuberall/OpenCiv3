using System;
using System.Collections.Generic;
using System.Linq;
using C7Engine;
using C7GameData;
using C7GameData.Save;
using EngineTests.Utils;
using Xunit;

namespace EngineTests.GameData;

public class HillClimateTest : IClassFixture<SaveGameFixture> {
	private const int MAP_SIZE = 20;

	// The terrain types of each ground texture file, by file id. The files
	// only contain cells for these three.
	private static readonly string[][] textureFileTerrains = {
		new[] { "tundra", "grassland", "coast" },
		new[] { "plains", "grassland", "coast" },
		new[] { "desert", "grassland", "coast" },
		new[] { "desert", "plains", "coast" },
		new[] { "desert", "grassland", "plains" },
	};

	private readonly SaveGameFixture saveGameFixture;
	private readonly List<TerrainType> terrainTypes;

	public HillClimateTest(SaveGameFixture fix) {
		saveGameFixture = fix;
		terrainTypes = fix.saveGame.TerrainTypes;
	}

	private TerrainType Terrain(string key) {
		return terrainTypes.Find(x => x.Key == key);
	}

	private void SetTerrain(Tile tile, string baseTerrain, string overlayTerrain = null) {
		tile.baseTerrainType = Terrain(baseTerrain);
		tile.overlayTerrainType = Terrain(overlayTerrain ?? baseTerrain);
	}

	// Makes a small map that has the same terrain everywhere.
	private GameMap MakeMap(string terrain) {
		GameMap map = new() { numTilesWide = MAP_SIZE, numTilesTall = MAP_SIZE };
		for (int y = 0; y < MAP_SIZE; y++) {
			for (int x = y % 2; x < MAP_SIZE; x += 2) {
				Tile tile = new(ID.None("tile")) { XCoordinate = x, YCoordinate = y };
				SetTerrain(tile, terrain);
				map.tiles.Add(tile);
			}
		}
		map.computeNeighbors();
		return map;
	}

	// Puts a hill in the middle of the map, on grassland like the generator does.
	private Tile AddHill(GameMap map) {
		Tile hill = map.tileAt(10, 10);
		SetTerrain(hill, "grassland", "hills");
		return hill;
	}

	private MapGeneratorData MakeGeneratorData(int seed, WorldCharacteristics.Temperature temperature) {
		return new MapGeneratorData(saveGameFixture.saveGame) {
			worldCharacteristics = new WorldCharacteristics {
				landform = WorldCharacteristics.Landform.Continents,
				oceanCoverage = WorldCharacteristics.OceanCoverage.Percent_60,
				age = WorldCharacteristics.Age.Billion_3,
				climate = WorldCharacteristics.Climate.Arid,
				temperature = temperature,
				worldSize = new WorldSize() { width = 100, height = 100 },
			},
			mapSeed = seed,
		};
	}

	[Theory]
	[InlineData("hills")]
	[InlineData("mountains")]
	[InlineData("volcano")]
	public void HillyTileInDesertBecomesDesert(string overlay) {
		GameMap map = MakeMap("desert");
		Tile hill = AddHill(map);
		SetTerrain(hill, "grassland", overlay);

		HillClimate.AssignClimates(map, terrainTypes);

		Assert.Equal("desert", hill.baseTerrainType.Key);
		Assert.Equal(overlay, hill.overlayTerrainType.Key);
	}

	[Theory]
	[InlineData("desert", "plains", "desert")]
	[InlineData("plains", "desert", "desert")]
	[InlineData("grassland", "plains", "plains")]
	[InlineData("grassland", "tundra", "tundra")]
	public void TiesHaveAFixedOrder(string north, string south, string expected) {
		GameMap map = MakeMap("coast");
		Tile hill = AddHill(map);
		SetTerrain(hill.neighbors[TileDirection.NORTH], north);
		SetTerrain(hill.neighbors[TileDirection.SOUTH], south);

		HillClimate.AssignClimates(map, terrainTypes);

		Assert.Equal(expected, hill.baseTerrainType.Key);
	}

	[Fact]
	public void NearestFlatLandDecides() {
		GameMap map = MakeMap("plains");
		Tile hill = AddHill(map);
		foreach (Tile neighbor in hill.neighbors.Values) {
			SetTerrain(neighbor, "coast");
		}
		SetTerrain(hill.neighbors[TileDirection.EAST], "desert");

		HillClimate.AssignClimates(map, terrainTypes);

		Assert.Equal("desert", hill.baseTerrainType.Key);
	}

	[Fact]
	public void HillInsideMountainRangeTakesClimateAroundTheRange() {
		GameMap map = MakeMap("plains");
		Tile hill = AddHill(map);
		foreach (Tile neighbor in hill.neighbors.Values) {
			SetTerrain(neighbor, "grassland", "mountains");
		}

		HillClimate.AssignClimates(map, terrainTypes);

		Assert.Equal("plains", hill.baseTerrainType.Key);
	}

	// Neither the desert nor the flood plains have a majority on their own.
	[Fact]
	public void FloodPlainCountsAsDesert() {
		GameMap map = MakeMap("coast");
		Tile hill = AddHill(map);
		SetTerrain(hill.neighbors[TileDirection.NORTH], "plains");
		SetTerrain(hill.neighbors[TileDirection.NORTHEAST], "plains");
		SetTerrain(hill.neighbors[TileDirection.SOUTH], "desert");
		SetTerrain(hill.neighbors[TileDirection.SOUTHWEST], "flood plain");
		SetTerrain(hill.neighbors[TileDirection.SOUTHEAST], "flood plain");

		HillClimate.AssignClimates(map, terrainTypes);

		Assert.Equal("desert", hill.baseTerrainType.Key);
	}

	[Theory]
	[InlineData("tundra", "desert")]
	[InlineData("tundra", "plains")]
	[InlineData("tundra", "flood plain")]
	[InlineData("desert", "tundra")]
	[InlineData("plains", "tundra")]
	public void GrasslandSeparatesTundraFromDesertAndPlains(string majority, string minority) {
		GameMap map = MakeMap("coast");
		Tile hill = AddHill(map);
		SetTerrain(hill.neighbors[TileDirection.NORTH], majority);
		SetTerrain(hill.neighbors[TileDirection.NORTHEAST], majority);
		SetTerrain(hill.neighbors[TileDirection.SOUTH], minority);

		HillClimate.AssignClimates(map, terrainTypes);

		Assert.Equal("grassland", hill.baseTerrainType.Key);
	}

	[Fact]
	public void HillInWaterStaysGrassland() {
		GameMap map = MakeMap("coast");
		Tile hill = AddHill(map);

		HillClimate.AssignClimates(map, terrainTypes);

		Assert.Equal("grassland", hill.baseTerrainType.Key);
	}

	[Fact]
	public void HillsAtTheMapEdgeWork() {
		GameMap map = MakeMap("desert");
		Tile corner = map.tileAt(0, 0);
		SetTerrain(corner, "grassland", "hills");

		HillClimate.AssignClimates(map, terrainTypes);

		Assert.Equal("desert", corner.baseTerrainType.Key);
	}

	// The hill meets the coast and the other two terrains in the corner north
	// of it. No texture file has all four, so the hill can't keep its climate.
	[Theory]
	[InlineData("desert", "plains")]
	[InlineData("plains", "desert")]
	public void CornerNeverHasDesertPlainsGrasslandAndCoast(string hillClimate, string other) {
		GameMap map = MakeMap("coast");
		Tile hill = AddHill(map);
		SetTerrain(hill.neighbors[TileDirection.NORTHWEST], other);
		SetTerrain(hill.neighbors[TileDirection.NORTHEAST], "grassland");
		SetTerrain(hill.neighbors[TileDirection.SOUTHWEST], hillClimate);
		SetTerrain(hill.neighbors[TileDirection.SOUTH], hillClimate);

		HillClimate.AssignClimates(map, terrainTypes);

		Assert.Equal("grassland", hill.baseTerrainType.Key);
	}

	[Theory]
	[InlineData(1, WorldCharacteristics.Temperature.Cool)]
	[InlineData(2, WorldCharacteristics.Temperature.Cool)]
	[InlineData(3, WorldCharacteristics.Temperature.Cool)]
	[InlineData(4, WorldCharacteristics.Temperature.Temperate)]
	[InlineData(5, WorldCharacteristics.Temperature.Temperate)]
	[InlineData(6, WorldCharacteristics.Temperature.Warm)]
	public void GeneratedMapHasMatchingGroundTextures(int seed, WorldCharacteristics.Temperature temperature) {
		GameMap map = MapGenerator.GenerateMap(MakeGeneratorData(seed, temperature));

		Assert.Contains(map.tiles, t => t.overlayTerrainType.isHilly() && t.baseTerrainType.Key == "desert");
		foreach (Tile tile in map.tiles) {
			AssertNoTundraConflict(tile);
			AssertTextureMatchesTerrain(tile);
		}
	}

	private static string GroundOf(Tile tile) {
		if (tile == Tile.NONE || tile.IsWater()) {
			return "coast";
		}
		return tile.baseTerrainType.Key == "flood plain" ? "desert" : tile.baseTerrainType.Key;
	}

	private static void AssertNoTundraConflict(Tile tile) {
		if (GroundOf(tile) == "tundra") {
			Assert.DoesNotContain(tile.neighbors.Values, t => GroundOf(t) is "desert" or "plains");
		}
	}

	// Reads the terrain of the four corner tiles back from the texture id. In
	// a file each corner tile is one digit of the id in base 3.
	private static void AssertTextureMatchesTerrain(Tile tile) {
		Tile[] corner = {
			tile.neighbors[TileDirection.NORTH],
			tile.neighbors[TileDirection.NORTHWEST],
			tile.neighbors[TileDirection.NORTHEAST],
			tile,
		};
		List<string> expected = corner.Select(GroundOf).ToList();
		bool onlyWater = expected.All(x => x == "coast");

		// Flat land can have all four terrains in a corner. That is a limit of
		// the biome assignment and not something hills can change.
		bool unsupported = expected.Distinct().Count() == 4
			&& corner.All(t => !t.overlayTerrainType.isHilly() || GroundOf(t) == "grassland");
		if (onlyWater || unsupported) {
			return;
		}

		string[] fileTerrains = textureFileTerrains[tile.ExtraInfo.BaseTerrainFileID];
		int id = tile.ExtraInfo.BaseTerrainImageID;
		List<string> actual = new() {
			fileTerrains[id % 3], fileTerrains[id / 3 % 3], fileTerrains[id / 9 % 3], fileTerrains[id / 27],
		};
		Assert.Equal(expected, actual);
	}

	// Makes the save an older version would have written: all hilly tiles are
	// on grassland, with ground textures for that.
	private SaveMap MakeOldSave(GameMap map, int seed) {
		foreach (Tile tile in map.tiles.Where(t => t.overlayTerrainType.isHilly())) {
			tile.baseTerrainType = Terrain("grassland");
		}
		TerrainTextureFiles.AssignTextureDetails(new Random(seed + 0xebac), terrainTypes, map);
		return new SaveMap(map) { hasHillClimates = false };
	}

	private GameMap LoadMap(SaveMap save) {
		return save.ToGameMap(saveGameFixture.saveGame.ToGameData(saveGameFixture.behaviors));
	}

	// The ground of all tiles, to compare maps.
	private static List<(string, int, int)> GetGround(SaveMap map) {
		return map.tiles.ConvertAll(t => (t.baseTerrain, t.extraInfo.BaseTerrainFileID, t.extraInfo.BaseTerrainImageID));
	}

	// An upgraded map is the same as one that has just been generated. This
	// includes the random water textures.
	[Fact]
	public void OldSaveIsUpgraded() {
		const int seed = 4;
		GameMap map = MapGenerator.GenerateMap(MakeGeneratorData(seed, WorldCharacteristics.Temperature.Temperate));
		SaveMap generated = new(map);
		SaveMap oldSave = MakeOldSave(map, seed);
		Assert.NotEqual(GetGround(generated), GetGround(oldSave));

		SaveMap upgraded = new(LoadMap(oldSave));

		Assert.Equal(GetGround(generated), GetGround(upgraded));
		Assert.True(upgraded.hasHillClimates);
	}

	[Fact]
	public void SaveWithRealBaseTerrainIsNotUpgraded() {
		GameMap map = MakeMap("desert");
		AddHill(map);
		SetTerrain(map.tileAt(4, 4), "plains", "mountains");
		TerrainTextureFiles.AssignTextureDetails(new Random(1), terrainTypes, map);
		SaveMap save = new(map);

		SaveMap loaded = new(LoadMap(save));

		Assert.Equal(GetGround(save), GetGround(loaded));
	}

	// Civ3 maps are marked when we import them, so they stay the same even if
	// all of their hills are on grassland.
	[Fact]
	public void MarkedSaveIsNotUpgraded() {
		GameMap map = MakeMap("desert");
		AddHill(map);
		TerrainTextureFiles.AssignTextureDetails(new Random(1), terrainTypes, map);
		SaveMap save = new(map) { hasHillClimates = true };

		SaveMap loaded = new(LoadMap(save));

		Assert.Equal(GetGround(save), GetGround(loaded));
	}
}
