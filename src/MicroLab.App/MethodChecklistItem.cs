using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using MicroLab.Methods.Abstractions;

namespace MicroLab.App;

public sealed partial class MethodChecklistItem : ObservableObject
{
    public MethodChecklistItem(MethodStepDefinition step, Func<string, bool>? getOption = null, Action<string, bool>? setOption = null)
    {
        Step = step;
        Options = new ObservableCollection<MethodOptionToggle>((step.Options ?? [])
            .Select(option => new MethodOptionToggle(option,
                () => getOption?.Invoke(option.Id) ?? false,
                value => setOption?.Invoke(option.Id, value))));
    }

    public MethodStepDefinition Step { get; }
    public ObservableCollection<MethodOptionToggle> Options { get; }

    [ObservableProperty] private bool _isCompleted;
    [ObservableProperty] private bool _isCurrent;

    public string Title => Step.Title;
    public string Summary => Step.Summary;
}

public sealed partial class MethodOptionToggle : ObservableObject
{
    private readonly Func<bool> _getter;
    private readonly Action<bool> _setter;

    public MethodOptionToggle(MethodOptionDefinition definition, Func<bool> getter, Action<bool> setter)
    {
        Definition = definition;
        _getter = getter;
        _setter = setter;
    }

    public MethodOptionDefinition Definition { get; }
    public string Label => Definition.Label;

    public bool IsChecked
    {
        get => _getter();
        set
        {
            if (IsChecked == value) return;
            _setter(value);
            OnPropertyChanged();
        }
    }
}
