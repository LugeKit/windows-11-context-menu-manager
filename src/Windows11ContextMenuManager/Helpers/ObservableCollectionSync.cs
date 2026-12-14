using System.Collections.ObjectModel;

namespace Windows11ContextMenuManager.Helpers;

internal static class ObservableCollectionSync
{
    public static bool Sync<T>(ObservableCollection<T> current, IReadOnlyList<T> target)
        where T : class
    {
        if (HasSameSequence(current, target))
            return false;

        var targetIndices = new Dictionary<T, int>(target.Count, ReferenceEqualityComparer.Instance);
        for (var i = 0; i < target.Count; i++)
            targetIndices[target[i]] = i;

        RemoveMissingItems(current, targetIndices);

        if (current.Count == 0)
        {
            foreach (var item in target)
                current.Add(item);

            return true;
        }

        var stationary = FindStationaryItems(current, targetIndices);

        for (var i = target.Count - 1; i >= 0; i--)
        {
            var item = target[i];
            if (stationary.Contains(item))
                continue;

            var oldIndex = IndexOfReference(current, item);
            if (i == target.Count - 1)
            {
                if (oldIndex < 0)
                    current.Add(item);
                else if (oldIndex != current.Count - 1)
                    current.Move(oldIndex, current.Count - 1);

                continue;
            }

            var anchorIndex = IndexOfReference(current, target[i + 1]);
            if (oldIndex < 0)
            {
                current.Insert(anchorIndex, item);
            }
            else
            {
                var targetIndex = oldIndex < anchorIndex ? anchorIndex - 1 : anchorIndex;
                if (oldIndex != targetIndex)
                    current.Move(oldIndex, targetIndex);
            }
        }

        return true;
    }

    private static void RemoveMissingItems<T>(ObservableCollection<T> current, Dictionary<T, int> targetIndices)
        where T : class
    {
        for (var i = current.Count - 1; i >= 0; i--)
        {
            if (!targetIndices.ContainsKey(current[i]))
                current.RemoveAt(i);
        }
    }

    private static bool HasSameSequence<T>(ObservableCollection<T> current, IReadOnlyList<T> target)
        where T : class
    {
        if (current.Count != target.Count)
            return false;

        for (var i = 0; i < target.Count; i++)
        {
            if (!ReferenceEquals(current[i], target[i]))
                return false;
        }

        return true;
    }

    private static int IndexOfReference<T>(ObservableCollection<T> list, T item)
        where T : class
    {
        for (var i = 0; i < list.Count; i++)
        {
            if (ReferenceEquals(list[i], item))
                return i;
        }

        return -1;
    }

    private static HashSet<T> FindStationaryItems<T>(
        IReadOnlyList<T> current,
        Dictionary<T, int> targetIndices)
        where T : class
    {
        var count = current.Count;
        var tailPositions = new List<int>(count);
        var tailValues = new List<int>(count);
        var previous = new int[count];
        Array.Fill(previous, -1);

        for (var i = 0; i < count; i++)
        {
            var value = targetIndices[current[i]];
            var pos = tailValues.BinarySearch(value);
            if (pos < 0)
                pos = ~pos;

            if (pos > 0)
                previous[i] = tailPositions[pos - 1];

            if (pos == tailValues.Count)
            {
                tailValues.Add(value);
                tailPositions.Add(i);
            }
            else
            {
                tailValues[pos] = value;
                tailPositions[pos] = i;
            }
        }

        var stationary = new HashSet<T>(tailValues.Count, ReferenceEqualityComparer.Instance);
        for (var index = tailPositions[^1]; index >= 0; index = previous[index])
            stationary.Add(current[index]);

        return stationary;
    }
}
