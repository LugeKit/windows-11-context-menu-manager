using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Windows11ContextMenuManager.ViewModels;

public partial class MenuSectionViewModel : ObservableObject
{
    private List<ItemViewModel> _allItems = [];

    public string Title { get; }

    [ObservableProperty]
    private bool _isExpanded = true;

    public ObservableCollection<ItemViewModel> DisplayItems { get; } = [];

    public int Count => DisplayItems.Count;

    public bool HasItems => DisplayItems.Count > 0;

    public MenuSectionViewModel(string title)
    {
        Title = title;
    }

    public void SetItems(List<ItemViewModel> items, string? search)
    {
        _allItems = items;
        ApplyFilter(search);
    }

    public void ApplyFilter(string? search)
    {
        IEnumerable<ItemViewModel> query = _allItems
            .OrderByDescending(x => x.IsEnabled)
            .ThenBy(x => x.DisplayName);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(x => x.MatchesSearch(term));
        }

        SyncDisplayItems(query.ToList());
    }

    public void SetAllItemsExpanded(bool isExpanded)
    {
        if (isExpanded)
            IsExpanded = true;

        foreach (var item in _allItems)
            item.IsExpanded = isExpanded;
    }

    private void SyncDisplayItems(List<ItemViewModel> target)
    {
        if (HasSameSequence(target))
            return;

        var previousCount = DisplayItems.Count;

        ApplyCollectionDiff(target);

        if (DisplayItems.Count != previousCount)
        {
            OnPropertyChanged(nameof(Count));
            if ((previousCount == 0) != (DisplayItems.Count == 0))
                OnPropertyChanged(nameof(HasItems));
        }
    }

    private void ApplyCollectionDiff(List<ItemViewModel> target)
    {
        var targetIndices = new Dictionary<ItemViewModel, int>(target.Count);
        for (var i = 0; i < target.Count; i++)
            targetIndices[target[i]] = i;

        RemoveMissingItems(targetIndices);

        if (DisplayItems.Count == 0)
        {
            foreach (var item in target)
                DisplayItems.Add(item);
            return;
        }

        var stationary = FindStationaryItems(DisplayItems, targetIndices);

        for (var i = target.Count - 1; i >= 0; i--)
        {
            var item = target[i];
            if (stationary.Contains(item))
                continue;

            var oldIndex = DisplayItems.IndexOf(item);
            if (i == target.Count - 1)
            {
                if (oldIndex < 0)
                    DisplayItems.Add(item);
                else if (oldIndex != DisplayItems.Count - 1)
                    DisplayItems.Move(oldIndex, DisplayItems.Count - 1);

                continue;
            }

            var anchorIndex = DisplayItems.IndexOf(target[i + 1]);
            if (oldIndex < 0)
            {
                DisplayItems.Insert(anchorIndex, item);
            }
            else
            {
                var targetIndex = oldIndex < anchorIndex ? anchorIndex - 1 : anchorIndex;
                if (oldIndex != targetIndex)
                    DisplayItems.Move(oldIndex, targetIndex);
            }
        }
    }

    private void RemoveMissingItems(Dictionary<ItemViewModel, int> targetIndices)
    {
        if (DisplayItems.Count == 0)
            return;

        if (DisplayItems.All(item => !targetIndices.ContainsKey(item)))
        {
            DisplayItems.Clear();
            return;
        }

        for (var i = DisplayItems.Count - 1; i >= 0; i--)
        {
            if (!targetIndices.ContainsKey(DisplayItems[i]))
                DisplayItems.RemoveAt(i);
        }
    }

    private bool HasSameSequence(List<ItemViewModel> target)
    {
        if (DisplayItems.Count != target.Count)
            return false;

        for (var i = 0; i < target.Count; i++)
        {
            if (!ReferenceEquals(DisplayItems[i], target[i]))
                return false;
        }

        return true;
    }

    private static HashSet<ItemViewModel> FindStationaryItems(
        IReadOnlyList<ItemViewModel> current,
        Dictionary<ItemViewModel, int> targetIndices)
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

        var stationary = new HashSet<ItemViewModel>(tailValues.Count);
        for (var index = tailPositions[^1]; index >= 0; index = previous[index])
            stationary.Add(current[index]);

        return stationary;
    }
}
