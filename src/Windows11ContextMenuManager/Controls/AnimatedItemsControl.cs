using System.Collections;
using System.Collections.Specialized;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace Windows11ContextMenuManager.Controls;

public class AnimatedItemsControl : Panel
{
    private const double MoveDurationSeconds = 0.25;
    private const double EnterDurationSeconds = 0.22;
    private const double ExitDurationSeconds = 0.18;
    private const double EnterInitialScale = 0.96;
    private const double ExitTargetScale = 0.96;
    private const double PositionEpsilon = 0.5;
    private const int ExitingZIndex = -2;
    private const int EnteringZIndex = -1;
    private const int MovedZIndex = 10;

    public static readonly StyledProperty<IEnumerable?> ItemsSourceProperty =
        AvaloniaProperty.Register<AnimatedItemsControl, IEnumerable?>(nameof(ItemsSource));

    public static readonly StyledProperty<IDataTemplate?> ItemTemplateProperty =
        AvaloniaProperty.Register<AnimatedItemsControl, IDataTemplate?>(nameof(ItemTemplate));

    public static readonly StyledProperty<bool> IsAnimationsEnabledProperty =
        AvaloniaProperty.Register<AnimatedItemsControl, bool>(nameof(IsAnimationsEnabled), defaultValue: true);

    private readonly List<ItemEntry> _activeEntries = [];
    private readonly List<ItemEntry> _exitingEntries = [];
    private INotifyCollectionChanged? _subscribedCollection;
    private ScalarAnimation _heightAnimation;
    private double _currentPanelHeight;
    private double _lastActiveHeight;
    private bool _hasInitialLayout;
    private bool _hasPendingCollectionChange;
    private bool _isFrameRequested;

    public IEnumerable? ItemsSource
    {
        get => GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }

    public IDataTemplate? ItemTemplate
    {
        get => GetValue(ItemTemplateProperty);
        set => SetValue(ItemTemplateProperty, value);
    }

    public bool IsAnimationsEnabled
    {
        get => GetValue(IsAnimationsEnabledProperty);
        set => SetValue(IsAnimationsEnabledProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == ItemsSourceProperty)
        {
            DetachItemsSource();
            AttachItemsSource(change.GetNewValue<IEnumerable?>());
        }
        else if (change.Property == ItemTemplateProperty)
        {
            var template = change.GetNewValue<IDataTemplate?>();
            foreach (var entry in _activeEntries)
                entry.Container.ContentTemplate = template;
        }
        else if (change.Property == IsAnimationsEnabledProperty && !change.GetNewValue<bool>())
        {
            FlushAnimations();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _hasInitialLayout = false;
        _hasPendingCollectionChange = false;
        FlushAnimations();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _hasInitialLayout = false;
        _hasPendingCollectionChange = false;
        _isFrameRequested = false;
        FlushAnimations();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var width = double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width;
        var childConstraint = new Size(availableSize.Width, double.PositiveInfinity);
        var activeHeight = 0.0;

        foreach (var entry in _activeEntries)
        {
            entry.Container.Measure(childConstraint);
            var desired = entry.Container.DesiredSize;
            if (desired.Width > width)
                width = desired.Width;

            activeHeight += desired.Height;
        }

        foreach (var entry in _exitingEntries)
            entry.Container.Measure(childConstraint);

        var now = Stopwatch.GetTimestamp();
        var displayHeight = ResolvePanelHeight(activeHeight, now);
        return new Size(width, Math.Max(0, displayHeight));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var now = Stopwatch.GetTimestamp();
        var animate = _hasInitialLayout && CanAnimate();
        var y = 0.0;

        foreach (var entry in _activeEntries)
        {
            var height = entry.Container.DesiredSize.Height;
            ArrangeActiveEntry(entry, y, finalSize.Width, height, animate, now);
            y += height;
        }

        foreach (var entry in _exitingEntries)
            ArrangeExitingEntry(entry, finalSize.Width, now);

        _hasInitialLayout = true;
        _hasPendingCollectionChange = false;
        UpdateClipToBounds();

        if (HasActiveAnimations())
            ScheduleFrame();

        return finalSize;
    }

    private double ResolvePanelHeight(double activeHeight, long now)
    {
        if (!_hasInitialLayout || !CanAnimate())
        {
            _heightAnimation = default;
            _currentPanelHeight = activeHeight;
            _lastActiveHeight = activeHeight;
            return activeHeight;
        }

        if (_hasPendingCollectionChange)
        {
            var currentHeight = _heightAnimation.IsActive
                ? _heightAnimation.Evaluate(now)
                : _currentPanelHeight;

            if (Math.Abs(currentHeight - activeHeight) > PositionEpsilon)
            {
                _heightAnimation = ScalarAnimation.Start(currentHeight, activeHeight, now, MoveDurationSeconds);
                _currentPanelHeight = currentHeight;
            }
            else
            {
                _heightAnimation = default;
                _currentPanelHeight = activeHeight;
            }

            _lastActiveHeight = activeHeight;
            return _currentPanelHeight;
        }

        var heightDelta = activeHeight - _lastActiveHeight;
        _lastActiveHeight = activeHeight;

        if (Math.Abs(heightDelta) > PositionEpsilon)
        {
            if (_heightAnimation.IsActive)
                _heightAnimation = _heightAnimation.ShiftBy(heightDelta);

            _currentPanelHeight += heightDelta;
        }

        if (_heightAnimation.IsActive)
        {
            _currentPanelHeight = _heightAnimation.Evaluate(now);
            if (_heightAnimation.IsCompleted(now))
            {
                _heightAnimation = default;
                _currentPanelHeight = activeHeight;
            }
        }
        else
        {
            _currentPanelHeight = activeHeight;
        }

        return _currentPanelHeight;
    }

    private void ArrangeActiveEntry(
        ItemEntry entry,
        double y,
        double width,
        double height,
        bool animate,
        long now)
    {
        var previousTargetY = entry.TargetY;
        var currentY = entry.GetCurrentY(now);
        entry.TargetY = y;

        if (!entry.HasPositioned)
        {
            entry.HasPositioned = true;
            if (entry.IsPendingEnter && animate)
            {
                entry.IsPendingEnter = false;
                StartEnterAnimation(entry, now);
            }
            else
            {
                entry.IsPendingEnter = false;
                SettleActiveEntry(entry);
            }
        }
        else if (_hasPendingCollectionChange && animate)
        {
            if (Math.Abs(currentY - y) > PositionEpsilon)
            {
                entry.YAnimation = ScalarAnimation.Start(currentY, y, now, MoveDurationSeconds);
                if (entry.IsExplicitlyMoved)
                    entry.Container.ZIndex = MovedZIndex;
            }
            else
            {
                entry.YAnimation = default;
                entry.IsExplicitlyMoved = false;
                if (!entry.IsEntering)
                    entry.Container.ZIndex = 0;
            }
        }
        else
        {
            var delta = y - previousTargetY;
            if (Math.Abs(delta) > PositionEpsilon && entry.YAnimation.IsActive)
                entry.YAnimation = entry.YAnimation.ShiftBy(delta);
        }

        entry.Container.Arrange(new Rect(0, y, width, height));
        ApplyEntryVisuals(entry, now);
    }

    private void ArrangeExitingEntry(ItemEntry entry, double width, long now)
    {
        if (entry.IsPendingExit)
        {
            entry.IsPendingExit = false;
            StartExitAnimation(entry, now);
        }

        var height = entry.Container.DesiredSize.Height;
        entry.Container.Arrange(new Rect(0, entry.TargetY, width, height));
        ApplyEntryVisuals(entry, now);
    }

    private void AttachItemsSource(IEnumerable? source)
    {
        ClearAllEntries();

        if (source is null)
            return;

        if (source is INotifyCollectionChanged notify)
        {
            _subscribedCollection = notify;
            notify.CollectionChanged += OnCollectionChanged;
        }

        foreach (var item in source)
        {
            var entry = CreateEntry(item, isPendingEnter: false);
            _activeEntries.Add(entry);
        }

        _hasPendingCollectionChange = false;
        InvalidateMeasure();
    }

    private void DetachItemsSource()
    {
        if (_subscribedCollection is not null)
        {
            _subscribedCollection.CollectionChanged -= OnCollectionChanged;
            _subscribedCollection = null;
        }
    }

    private void OnCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        var animate = _hasInitialLayout && CanAnimate();
        var now = Stopwatch.GetTimestamp();

        switch (e.Action)
        {
            case NotifyCollectionChangedAction.Add:
                HandleAdd(e, animate, now);
                break;
            case NotifyCollectionChangedAction.Remove:
                HandleRemove(e, animate, now);
                break;
            case NotifyCollectionChangedAction.Move:
                HandleMove(e);
                break;
            case NotifyCollectionChangedAction.Replace:
                HandleReplace(e, animate, now);
                break;
            case NotifyCollectionChangedAction.Reset:
                HandleReset(animate, now);
                break;
        }

        if (animate)
        {
            _hasPendingCollectionChange = true;
            if (_exitingEntries.Count > 0)
                ScheduleFrame();
        }

        InvalidateMeasure();
        InvalidateArrange();
    }

    private void HandleAdd(NotifyCollectionChangedEventArgs e, bool animate, long now)
    {
        if (e.NewItems is null || e.NewItems.Count == 0)
            return;

        var insertIndex = e.NewStartingIndex >= 0
            ? Math.Min(e.NewStartingIndex, _activeEntries.Count)
            : _activeEntries.Count;

        foreach (var item in e.NewItems)
        {
            var entry = CreateOrRescueEntry(item, animate, now);
            _activeEntries.Insert(insertIndex++, entry);
        }
    }

    private void HandleRemove(NotifyCollectionChangedEventArgs e, bool animate, long now)
    {
        if (e.OldItems is null || e.OldItems.Count == 0)
            return;

        if (e.OldStartingIndex >= 0 && e.OldStartingIndex + e.OldItems.Count <= _activeEntries.Count)
        {
            for (var i = e.OldItems.Count - 1; i >= 0; i--)
            {
                var entry = _activeEntries[e.OldStartingIndex + i];
                _activeEntries.RemoveAt(e.OldStartingIndex + i);
                BeginExitEntry(entry, animate, now);
            }

            return;
        }

        foreach (var item in e.OldItems)
        {
            var index = FindEntryIndex(_activeEntries, item);
            if (index < 0)
                continue;

            var entry = _activeEntries[index];
            _activeEntries.RemoveAt(index);
            BeginExitEntry(entry, animate, now);
        }
    }

    private void HandleMove(NotifyCollectionChangedEventArgs e)
    {
        if (e.OldItems is null || e.OldItems.Count == 0)
            return;

        var count = e.OldItems.Count;
        var oldIndex = e.OldStartingIndex;
        var newIndex = e.NewStartingIndex;

        if (oldIndex < 0 || newIndex < 0 || oldIndex + count > _activeEntries.Count)
            return;

        var moved = _activeEntries.GetRange(oldIndex, count);
        _activeEntries.RemoveRange(oldIndex, count);

        var clampedNewIndex = Math.Min(newIndex, _activeEntries.Count);
        foreach (var entry in moved)
            entry.IsExplicitlyMoved = true;

        _activeEntries.InsertRange(clampedNewIndex, moved);
    }

    private void HandleReplace(NotifyCollectionChangedEventArgs e, bool animate, long now)
    {
        if (e.OldItems is null || e.NewItems is null)
            return;

        var startIndex = Math.Max(0, e.NewStartingIndex);
        for (var i = 0; i < e.OldItems.Count && startIndex < _activeEntries.Count; i++)
        {
            var oldEntry = _activeEntries[startIndex];
            _activeEntries.RemoveAt(startIndex);
            BeginExitEntry(oldEntry, animate, now);
        }

        foreach (var item in e.NewItems)
        {
            var entry = CreateOrRescueEntry(item, animate, now);
            _activeEntries.Insert(Math.Min(startIndex++, _activeEntries.Count), entry);
        }
    }

    private void HandleReset(bool animate, long now)
    {
        if (!animate)
        {
            ClearAllEntries();
            if (ItemsSource is not null)
            {
                foreach (var item in ItemsSource)
                    _activeEntries.Add(CreateEntry(item, isPendingEnter: false));
            }

            return;
        }

        var nextItems = ItemsSource?.Cast<object>().ToList() ?? [];
        var existingByRef = new Dictionary<object, ItemEntry>(_activeEntries.Count, ReferenceEqualityComparer.Instance);
        foreach (var entry in _activeEntries)
            existingByRef[entry.Item] = entry;

        var retained = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var nextEntries = new List<ItemEntry>(nextItems.Count);

        foreach (var item in nextItems)
        {
            if (existingByRef.TryGetValue(item, out var existing))
            {
                retained.Add(item);
                nextEntries.Add(existing);
            }
            else
            {
                nextEntries.Add(CreateOrRescueEntry(item, animate: true, now));
            }
        }

        foreach (var entry in _activeEntries)
        {
            if (!retained.Contains(entry.Item))
                BeginExitEntry(entry, animate: true, now);
        }

        _activeEntries.Clear();
        _activeEntries.AddRange(nextEntries);
    }

    private ItemEntry CreateOrRescueEntry(object item, bool animate, long now)
    {
        var exitingIndex = FindEntryIndex(_exitingEntries, item);
        if (exitingIndex >= 0)
        {
            var rescued = _exitingEntries[exitingIndex];
            _exitingEntries.RemoveAt(exitingIndex);
            RescueExitingEntry(rescued, animate, now);
            return rescued;
        }

        return CreateEntry(item, isPendingEnter: animate);
    }

    private ItemEntry CreateEntry(object item, bool isPendingEnter)
    {
        var scale = new ScaleTransform(1, 1);
        var translate = new TranslateTransform(0, 0);
        var transforms = new TransformGroup();
        transforms.Children.Add(scale);
        transforms.Children.Add(translate);

        var presenter = new ContentPresenter
        {
            DataContext = item,
            Content = item,
            ContentTemplate = ItemTemplate,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            RenderTransformOrigin = RelativePoint.Center,
            RenderTransform = transforms
        };

        Children.Add(presenter);

        return new ItemEntry(item, presenter, scale, translate)
        {
            IsPendingEnter = isPendingEnter
        };
    }

    private static void RescueExitingEntry(ItemEntry entry, bool animate, long now)
    {
        entry.IsExiting = false;
        entry.IsPendingExit = false;
        entry.Container.IsHitTestVisible = true;
        entry.Container.Focusable = true;

        if (!animate)
        {
            SettleActiveEntry(entry);
            return;
        }

        entry.TargetY = entry.GetCurrentY(now);
        entry.YAnimation = default;
        entry.IsEntering = true;
        entry.Container.ZIndex = EnteringZIndex;
        entry.OpacityAnimation = ScalarAnimation.Start(entry.GetCurrentOpacity(now), 1.0, now, EnterDurationSeconds);
        entry.ScaleAnimation = ScalarAnimation.Start(entry.GetCurrentScale(now), 1.0, now, EnterDurationSeconds);
    }

    private void BeginExitEntry(ItemEntry entry, bool animate, long now)
    {
        if (!animate || !entry.HasPositioned)
        {
            RemoveEntryContainer(entry);
            return;
        }

        entry.TargetY = entry.GetCurrentY(now);
        entry.YAnimation = default;
        entry.IsPendingEnter = false;
        entry.IsEntering = false;
        entry.IsExplicitlyMoved = false;
        entry.IsExiting = true;
        entry.IsPendingExit = true;
        entry.Container.IsHitTestVisible = false;
        entry.Container.Focusable = false;
        entry.Container.ZIndex = ExitingZIndex;

        _exitingEntries.Add(entry);
    }

    private static void StartEnterAnimation(ItemEntry entry, long now)
    {
        entry.IsEntering = true;
        entry.Container.ZIndex = EnteringZIndex;
        entry.YAnimation = default;
        entry.OpacityAnimation = ScalarAnimation.Start(0.0, 1.0, now, EnterDurationSeconds);
        entry.ScaleAnimation = ScalarAnimation.Start(EnterInitialScale, 1.0, now, EnterDurationSeconds);
    }

    private static void StartExitAnimation(ItemEntry entry, long now)
    {
        entry.OpacityAnimation = ScalarAnimation.Start(entry.GetCurrentOpacity(now), 0.0, now, ExitDurationSeconds);
        entry.ScaleAnimation = ScalarAnimation.Start(entry.GetCurrentScale(now), ExitTargetScale, now, ExitDurationSeconds);
    }

    private static void SettleActiveEntry(ItemEntry entry)
    {
        entry.IsPendingEnter = false;
        entry.IsEntering = false;
        entry.IsExplicitlyMoved = false;
        entry.YAnimation = default;
        entry.OpacityAnimation = default;
        entry.ScaleAnimation = default;
        entry.Container.Opacity = 1.0;
        entry.Container.ZIndex = 0;
        entry.ScaleTransform.ScaleX = 1.0;
        entry.ScaleTransform.ScaleY = 1.0;
        entry.TranslateTransform.Y = 0.0;
    }

    private void RemoveEntryContainer(ItemEntry entry)
    {
        Children.Remove(entry.Container);
        entry.Container.Content = null;
        entry.Container.DataContext = null;
    }

    private void ClearAllEntries()
    {
        foreach (var entry in _activeEntries)
            RemoveEntryContainer(entry);

        foreach (var entry in _exitingEntries)
            RemoveEntryContainer(entry);

        _activeEntries.Clear();
        _exitingEntries.Clear();
        _heightAnimation = default;
        _currentPanelHeight = 0;
        _lastActiveHeight = 0;
        ClipToBounds = false;
    }

    private void FlushAnimations()
    {
        foreach (var entry in _exitingEntries)
            RemoveEntryContainer(entry);

        _exitingEntries.Clear();

        foreach (var entry in _activeEntries)
            SettleActiveEntry(entry);

        _heightAnimation = default;
        _currentPanelHeight = _lastActiveHeight;
        ClipToBounds = false;
        InvalidateMeasure();
    }

    private void ScheduleFrame()
    {
        if (_isFrameRequested)
            return;

        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel is null)
            return;

        _isFrameRequested = true;
        topLevel.RequestAnimationFrame(OnAnimationFrame);
    }

    private void OnAnimationFrame(TimeSpan _)
    {
        _isFrameRequested = false;

        if (!IsAttachedToVisualTree() || !IsEffectivelyVisible)
        {
            FlushAnimations();
            return;
        }

        var now = Stopwatch.GetTimestamp();

        if (_heightAnimation.IsActive)
        {
            _currentPanelHeight = _heightAnimation.Evaluate(now);
            if (_heightAnimation.IsCompleted(now))
            {
                _heightAnimation = default;
                _currentPanelHeight = _lastActiveHeight;
            }

            InvalidateMeasure();
        }

        foreach (var entry in _activeEntries)
            ApplyEntryVisuals(entry, now);

        for (var i = _exitingEntries.Count - 1; i >= 0; i--)
        {
            var entry = _exitingEntries[i];
            if (entry.IsPendingExit)
            {
                entry.IsPendingExit = false;
                StartExitAnimation(entry, now);
            }

            ApplyEntryVisuals(entry, now);

            if (!entry.HasActiveAnimation)
            {
                _exitingEntries.RemoveAt(i);
                RemoveEntryContainer(entry);
            }
        }

        UpdateClipToBounds();

        if (HasActiveAnimations())
            ScheduleFrame();
    }

    private static void ApplyEntryVisuals(ItemEntry entry, long now)
    {
        if (entry.YAnimation.IsActive)
        {
            var currentY = entry.YAnimation.Evaluate(now);
            entry.TranslateTransform.Y = currentY - entry.TargetY;

            if (entry.YAnimation.IsCompleted(now))
            {
                entry.YAnimation = default;
                entry.TranslateTransform.Y = 0.0;
                entry.IsExplicitlyMoved = false;
                if (!entry.IsEntering && !entry.IsExiting)
                    entry.Container.ZIndex = 0;
            }
        }
        else
        {
            entry.TranslateTransform.Y = 0.0;
        }

        if (entry.OpacityAnimation.IsActive)
        {
            entry.Container.Opacity = entry.OpacityAnimation.Evaluate(now);
            if (entry.OpacityAnimation.IsCompleted(now))
            {
                entry.OpacityAnimation = default;
                entry.Container.Opacity = entry.IsExiting ? 0.0 : 1.0;
            }
        }

        if (entry.ScaleAnimation.IsActive)
        {
            var scale = entry.ScaleAnimation.Evaluate(now);
            entry.ScaleTransform.ScaleX = scale;
            entry.ScaleTransform.ScaleY = scale;

            if (entry.ScaleAnimation.IsCompleted(now))
            {
                entry.ScaleAnimation = default;
                var endScale = entry.IsExiting ? ExitTargetScale : 1.0;
                entry.ScaleTransform.ScaleX = endScale;
                entry.ScaleTransform.ScaleY = endScale;
            }
        }

        if (entry.IsEntering && !entry.OpacityAnimation.IsActive && !entry.ScaleAnimation.IsActive)
        {
            entry.IsEntering = false;
            if (!entry.IsExplicitlyMoved)
                entry.Container.ZIndex = 0;
        }
    }

    private void UpdateClipToBounds()
    {
        ClipToBounds = _heightAnimation.IsActive || _exitingEntries.Count > 0;
    }

    private bool HasActiveAnimations()
    {
        if (_heightAnimation.IsActive || _exitingEntries.Count > 0)
            return true;

        foreach (var entry in _activeEntries)
        {
            if (entry.HasActiveAnimation)
                return true;
        }

        return false;
    }

    private bool CanAnimate() => IsAnimationsEnabled && IsEffectivelyVisible;

    private bool IsAttachedToVisualTree() => VisualRoot is not null;

    private static int FindEntryIndex(List<ItemEntry> entries, object item)
    {
        for (var i = 0; i < entries.Count; i++)
        {
            if (ReferenceEquals(entries[i].Item, item))
                return i;
        }

        return -1;
    }

    private sealed class ItemEntry(
        object item,
        ContentPresenter container,
        ScaleTransform scaleTransform,
        TranslateTransform translateTransform)
    {
        public object Item { get; } = item;

        public ContentPresenter Container { get; } = container;

        public ScaleTransform ScaleTransform { get; } = scaleTransform;

        public TranslateTransform TranslateTransform { get; } = translateTransform;

        public double TargetY { get; set; }

        public bool HasPositioned { get; set; }

        public bool IsPendingEnter { get; set; }

        public bool IsEntering { get; set; }

        public bool IsExplicitlyMoved { get; set; }

        public bool IsExiting { get; set; }

        public bool IsPendingExit { get; set; }

        public ScalarAnimation YAnimation { get; set; }

        public ScalarAnimation OpacityAnimation { get; set; }

        public ScalarAnimation ScaleAnimation { get; set; }

        public bool HasActiveAnimation =>
            YAnimation.IsActive || OpacityAnimation.IsActive || ScaleAnimation.IsActive;

        public double GetCurrentY(long now) =>
            YAnimation.IsActive ? YAnimation.Evaluate(now) : TargetY;

        public double GetCurrentOpacity(long now) =>
            OpacityAnimation.IsActive ? OpacityAnimation.Evaluate(now) : Container.Opacity;

        public double GetCurrentScale(long now) =>
            ScaleAnimation.IsActive ? ScaleAnimation.Evaluate(now) : ScaleTransform.ScaleX;
    }

    private readonly struct ScalarAnimation(double from, double to, long startTimestamp, double durationSeconds)
    {
        public bool IsActive { get; } = durationSeconds > 0;

        public static ScalarAnimation Start(double from, double to, long now, double durationSeconds) =>
            new(from, to, now, durationSeconds);

        public ScalarAnimation ShiftBy(double delta) =>
            IsActive ? new(from + delta, to + delta, startTimestamp, durationSeconds) : default;

        public double Evaluate(long now)
        {
            if (!IsActive)
                return to;

            var progress = GetProgress(now);
            var eased = 1.0 - Math.Pow(1.0 - progress, 3);
            return from + (to - from) * eased;
        }

        public bool IsCompleted(long now) => !IsActive || GetProgress(now) >= 1.0;

        private double GetProgress(long now)
        {
            var elapsed = Stopwatch.GetElapsedTime(startTimestamp, now).TotalSeconds;
            return Math.Clamp(elapsed / durationSeconds, 0.0, 1.0);
        }
    }
}
