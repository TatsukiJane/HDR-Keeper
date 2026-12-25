using System.Windows.Markup;
using AutoHdr.Core;

namespace AutoHdr.UI;

/// <summary>A row of the Displays tab: a display registry record plus the current state.</summary>
public sealed class MonitorRow : Observable
{
    readonly Action<string, bool> setAuto;

    public MonitorRow(string key, Action<string, bool> setAuto)
    {
        Key = key;
        this.setAuto = setAuto;
    }

    /// <summary>The table cells are named after the row object for screen readers.</summary>
    public override string ToString() => Name;

    public string Key { get; }
    public string Name { get; set => Set(ref field, value); } = "";
    public string Details { get; set => Set(ref field, value); } = "";
    public bool Connected { get; set { if (Set(ref field, value)) Raise(nameof(StateText)); } }
    public bool HdrSupported { get; set { if (Set(ref field, value)) Raise(nameof(StateText)); } }
    public bool HdrOn { get; set { if (Set(ref field, value)) Raise(nameof(StateText)); } }
    public bool IsVirtual { get; set; }

    /// <summary>The saved game mode as text, null if none is set up.</summary>
    public string? Preset { get; set => Set(ref field, value); }

    /// <summary>What the game mode setup is doing right now: shown instead of the HDR state.</summary>
    public string? Activity { get; set { if (Set(ref field, value)) Raise(nameof(StateText)); } }

    public bool CanToggle => Connected && HdrSupported;
    public bool CanForget => !Connected;
    public bool CanSetupMode => Connected && !IsVirtual;

    bool silent;

    public bool AutoHdr
    {
        get;
        set
        {
            if (!Set(ref field, value)) return;
            if (!silent) setAuto(Key, value);
        }
    }

    public string StateText => Activity ?? (!Connected ? Loc.T("Не подключён", "Not connected")
        : !HdrSupported ? Loc.T("HDR не поддерживается", "HDR not supported")
        : HdrOn ? Loc.T("HDR включён", "HDR on") : Loc.T("HDR выключен", "HDR off"));

    /// <summary>Update the switch with the value from the display registry without writing it back.</summary>
    public void SetAutoSilently(bool value)
    {
        silent = true;
        try { AutoHdr = value; }
        finally { silent = false; }
    }

    public void RaiseAll()
    {
        Raise(nameof(CanToggle));
        Raise(nameof(CanForget));
        Raise(nameof(CanSetupMode));
        Raise(nameof(StateText));
    }
}

/// <summary>A string in the UI language in markup: <c>{ui:Tr 'Игры', 'Games'}</c>. The window is recreated when the language changes.</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class TrExtension(string ru, string en) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider) => Loc.T(ru, en);
}
