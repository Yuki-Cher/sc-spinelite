using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using YukkuriMovieMaker.Commons;

namespace SCSpineLite;

internal sealed class SpineAnimationSelectorAttribute : PropertyEditorForTachieParameterAttribute
{
    sealed record Choice(string Value, string Label);

    sealed class AnimationCombo : ComboBox
    {
        internal Action? RefreshChoices;
        internal bool ShowAll;
        protected override void OnDropDownOpened(EventArgs e)
        {
            RefreshChoices?.Invoke();
            base.OnDropDownOpened(e);
        }
    }

    public SpineAnimationRole Role { get; set; }
    public bool Idle { get; set; }
    public bool Lip { get; set; }

    public override FrameworkElement Create() => new AnimationCombo
    {
        MaxDropDownHeight = 320,
        DisplayMemberPath = nameof(Choice.Label),
        SelectedValuePath = nameof(Choice.Value),
    };

    public override void SetBindings(FrameworkElement control, object item, object propertyOwner, PropertyInfo propertyInfo)
    {
        if (control is not AnimationCombo combo) return;
        var all = new MenuItem { Header = "显示全部动作（兼容）", IsCheckable = true };
        all.Click += (_, _) => { combo.ShowAll = all.IsChecked; combo.RefreshChoices?.Invoke(); };
        combo.ContextMenu = new ContextMenu();
        combo.ContextMenu.Items.Add(all);
        combo.ToolTip = "按轨道职责列出常用动作；右键可显示全部动作。已有动作值会保留。";
        var binding = new Binding(propertyInfo.Name)
        {
            Source = propertyOwner,
            Mode = BindingMode.TwoWay,
            UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged,
            TargetNullValue = "",
        };

        combo.RefreshChoices = () =>
        {
            var character = CharacterParameter as SpineLiteCharacterParameter;
            var current = propertyInfo.GetValue(propertyOwner) as string;
            var names = SpineAnimationCatalog.GetNames(character?.SkeletonPath)
                .Where(name => ScPlayback.IsLip(name) == Lip
                    && (Lip || combo.ShowAll || SpineAnimationCatalog.Matches(name, Role)))
                .Select(name => new Choice(name, name))
                .ToList();
            names.Insert(0, new Choice("", Idle ? "（待机）" : "（无）"));
            if (!string.IsNullOrEmpty(current) && !names.Any(choice => choice.Value == current))
                names.Insert(0, new Choice(current, current == ScPlayback.LegacyIdle ? "（待机）" : current));

            // Changing ItemsSource can clear the selection. Detach first so it cannot clear the saved value.
            BindingOperations.ClearBinding(combo, Selector.SelectedValueProperty);
            combo.ItemsSource = names;
            combo.SetBinding(Selector.SelectedValueProperty, binding);
        };
        combo.RefreshChoices();
    }

    public override void ClearBindings(FrameworkElement control)
    {
        if (control is not AnimationCombo combo) return;
        combo.RefreshChoices = null;
        combo.ContextMenu = null;
        BindingOperations.ClearBinding(combo, Selector.SelectedValueProperty);
        combo.ItemsSource = null;
    }
}
