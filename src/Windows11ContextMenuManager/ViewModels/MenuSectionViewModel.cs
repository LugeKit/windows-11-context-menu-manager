using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Windows11ContextMenuManager.Helpers;

namespace Windows11ContextMenuManager.ViewModels;

public partial class MenuSectionViewModel : ObservableObject
{
    private List<ItemViewModel> _allItems = [];

    public string Title { get; }

    [ObservableProperty]
    private bool _isExpanded = true;

    [ObservableProperty]
    private bool _isAnimationsEnabled;

    public ObservableCollection<ItemViewModel> DisplayItems { get; } = [];

    public int Count => DisplayItems.Count;

    public bool HasItems => DisplayItems.Count > 0;

    public MenuSectionViewModel(string title)
    {
        Title = title;
    }

    public void SetItems(List<ItemViewModel> items, string? search)
    {
        _allItems = ReconcileItems(items);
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

    private List<ItemViewModel> ReconcileItems(List<ItemViewModel> incoming)
    {
        if (_allItems.Count == 0)
            return incoming;

        var existingById = _allItems.ToDictionary(x => x.Id, StringComparer.Ordinal);
        var reconciled = new List<ItemViewModel>(incoming.Count);

        foreach (var candidate in incoming)
        {
            if (existingById.TryGetValue(candidate.Id, out var existing) &&
                existing.HasSameMetadata(candidate))
            {
                existing.SyncIsEnabled();
                reconciled.Add(existing);
            }
            else
            {
                reconciled.Add(candidate);
            }
        }

        return reconciled;
    }

    private void SyncDisplayItems(List<ItemViewModel> target)
    {
        var previousCount = DisplayItems.Count;
        if (!ObservableCollectionSync.Sync(DisplayItems, target))
            return;

        if (DisplayItems.Count != previousCount)
        {
            OnPropertyChanged(nameof(Count));
            if ((previousCount == 0) != (DisplayItems.Count == 0))
                OnPropertyChanged(nameof(HasItems));
        }
    }
}
