using QuickTranslate.App.Services;
using QuickTranslate.Core.Settings;

namespace QuickTranslate.App.ViewModels;

public sealed class LanguagesViewModel : PageViewModel
{
    public LanguagesViewModel(SettingsService settings) : base("Idiomas", "", settings)
    {
    }

    public IReadOnlyList<LanguageInfo> Sources => LanguageCatalog.Sources;
    public IReadOnlyList<LanguageInfo> Targets => LanguageCatalog.Targets;

    public LanguageInfo OutgoingSource
    {
        get => Find(Sources, Settings.Current.Languages.OutgoingSource);
        set => SetSetting(() => Settings.Current.Languages.OutgoingSource, v => Settings.Current.Languages.OutgoingSource = v, value.Code);
    }

    public LanguageInfo OutgoingTarget
    {
        get => Find(Targets, Settings.Current.Languages.OutgoingTarget);
        set => SetSetting(() => Settings.Current.Languages.OutgoingTarget, v => Settings.Current.Languages.OutgoingTarget = v, value.Code);
    }

    public LanguageInfo IncomingTarget
    {
        get => Find(Targets, Settings.Current.Languages.IncomingTarget);
        set => SetSetting(() => Settings.Current.Languages.IncomingTarget, v => Settings.Current.Languages.IncomingTarget = v, value.Code);
    }

    private static LanguageInfo Find(IReadOnlyList<LanguageInfo> list, string code) =>
        list.FirstOrDefault(l => string.Equals(l.Code, code, StringComparison.OrdinalIgnoreCase)) ?? list[0];
}
