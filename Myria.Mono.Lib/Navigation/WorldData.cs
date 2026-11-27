namespace Myria.Mono.Lib.Navigation;

/// <summary>Where the shared world data lands in every project that references Myria.Mono.Lib.</summary>
public static class WorldData
{
    /// <summary>The navmesh (faces with room ids and terrain), relative to the output folder.</summary>
    public static readonly string NavMeshPath = Path.Combine("Content", "world.json");

    /// <summary>Loads the shipped navmesh.</summary>
    public static NavMesh LoadNavMesh() => NavMeshLoader.Load(NavMeshPath);
}
