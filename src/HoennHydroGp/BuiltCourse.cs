// What the setup puts beside the course for a player's view. Part of the race mod, CC BY-NC-SA 3.0 (LICENSE.md).

namespace EmeraldExpansion.Mods.WaterRace;

internal static class BuiltCourse
{
    /// <summary>In the course's folder, what lies under the finish, and the view's flat pictures.</summary>
    public const string UnderwaterFolder = "underwater", PicturesFolder = "pictures";

    /// <summary>
    /// The map the racers dive to at the finish, on Route 128's place in the course. It is built apart from the course, whose walls and
    /// open sea come from all of its maps.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, int[]> Underwater = new Dictionary<string, int[]> { ["MAP_UNDERWATER_ROUTE128"] = [640, 220, 120, 40] };
}
