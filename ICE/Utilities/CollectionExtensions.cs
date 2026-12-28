using System.Collections.Generic;

namespace ICE.Utilities;

public static class CollectionExtensions
{
    /// <summary>True if there's at least one thing that's in both of them</summary>
    public static bool ContainsAny<T>(this IEnumerable<T> list, IEnumerable<T> values) => values.Any(list.Contains);
}
