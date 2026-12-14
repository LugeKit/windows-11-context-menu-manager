using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;

namespace Windows11ContextMenuManager.Controls;

[PseudoClasses(":animated")]
public class AnimatedTabControl : TabControl
{
    public static readonly StyledProperty<bool> IsAnimationsEnabledProperty =
        AvaloniaProperty.Register<AnimatedTabControl, bool>(nameof(IsAnimationsEnabled), defaultValue: true);

    private AnimatedTabStripHost? _tabStripHost;
    private AnimatedTabContentHost? _contentHost;
    private int _lastSelectedIndex = -1;
    private int _lastContentIndex = -1;

    public AnimatedTabControl()
    {
        PseudoClasses.Set(":animated", true);
    }

    protected override Type StyleKeyOverride => typeof(TabControl);

    public bool IsAnimationsEnabled
    {
        get => GetValue(IsAnimationsEnabledProperty);
        set => SetValue(IsAnimationsEnabledProperty, value);
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        DetachTemplateParts();
        base.OnApplyTemplate(e);

        _tabStripHost = e.NameScope.Find<AnimatedTabStripHost>("PART_TabStripHost");
        _contentHost = e.NameScope.Find<AnimatedTabContentHost>("PART_ContentHost");

        if (_tabStripHost is not null)
        {
            _tabStripHost.IsAnimationsEnabled = IsAnimationsEnabled;
            _tabStripHost.TabStripPlacement = TabStripPlacement;
            _tabStripHost.SelectedTabProvider = GetSelectedTabContainer;
            _tabStripHost.SetIndicator(e.NameScope.Find<Border>("PART_SelectionIndicator"));
        }

        if (_contentHost is not null)
        {
            _contentHost.IsAnimationsEnabled = IsAnimationsEnabled;
            _contentHost.SetContent(
                SelectedContent,
                SelectedContentTemplate,
                direction: 0,
                vertical: IsVerticalTabStrip(),
                animate: false);
        }

        _lastSelectedIndex = SelectedIndex;
        _lastContentIndex = ResolveSelectedIndex();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == IsAnimationsEnabledProperty)
        {
            var enabled = change.GetNewValue<bool>();
            if (_tabStripHost is not null)
                _tabStripHost.IsAnimationsEnabled = enabled;
            if (_contentHost is not null)
                _contentHost.IsAnimationsEnabled = enabled;
        }
        else if (change.Property == TabStripPlacementProperty)
        {
            if (_tabStripHost is not null)
            {
                _tabStripHost.TabStripPlacement = change.GetNewValue<Dock>();
                _tabStripHost.ResetIndicator();
            }
        }
        else if (change.Property == SelectedIndexProperty)
        {
            var newIndex = change.GetNewValue<int>();
            var animate = _lastSelectedIndex >= 0 && newIndex >= 0 && newIndex != _lastSelectedIndex;
            _lastSelectedIndex = newIndex;
            _tabStripHost?.NotifySelectionChanged(animate);
        }
        else if (change.Property == SelectedContentProperty)
        {
            var currentIndex = ResolveSelectedIndex();
            var direction = _lastContentIndex >= 0 && currentIndex >= 0 && currentIndex != _lastContentIndex
                ? Math.Sign(currentIndex - _lastContentIndex)
                : 0;

            _lastContentIndex = currentIndex >= 0
                ? currentIndex
                : (SelectedContent is null ? -1 : _lastContentIndex);

            _contentHost?.SetContent(
                SelectedContent,
                SelectedContentTemplate,
                direction,
                IsVerticalTabStrip(),
                animate: direction != 0);
        }
        else if (change.Property == SelectedContentTemplateProperty)
        {
            _contentHost?.UpdateContentTemplate(SelectedContentTemplate);
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _lastSelectedIndex = SelectedIndex;
        _lastContentIndex = ResolveSelectedIndex();
    }

    private Control? GetSelectedTabContainer() =>
        SelectedIndex >= 0 ? ContainerFromIndex(SelectedIndex) : null;

    private int ResolveSelectedIndex()
    {
        if (SelectedItem is not null)
        {
            var index = Items.IndexOf(SelectedItem);
            if (index >= 0)
                return index;
        }

        return SelectedIndex;
    }

    private bool IsVerticalTabStrip() => TabStripPlacement is Dock.Left or Dock.Right;

    private void DetachTemplateParts()
    {
        if (_tabStripHost is not null)
        {
            _tabStripHost.SelectedTabProvider = null;
            _tabStripHost.SetIndicator(null);
            _tabStripHost = null;
        }

        if (_contentHost is not null)
        {
            _contentHost.ClearContent();
            _contentHost = null;
        }
    }
}
