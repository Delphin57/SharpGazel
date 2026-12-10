using System.Collections.Generic;

namespace SharpGazel;

internal static class ListExtensions
{
    internal static T PopFront<T>(this List<T> items)
    {
        T item = items[0];
        items.RemoveAt(0);
        return item;
    }
}

