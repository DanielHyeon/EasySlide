using System;
using System.Windows.Markup;
using Axicultus.Localization;

namespace Axicultus.Atem;

/// <summary>
/// The ATEM texts: Localization/Text/&lt;Area&gt;.resx (English) and &lt;Area&gt;.ko.resx (Korean) of this library, in the
/// UI language the host chose (<see cref="UiLanguage"/>). Code: <c>AtemText.Get("AtemCameraRow", "Reconnect")</c>; XAML:
/// <c>{loc:Text AtemCameraRow.Reconnect}</c> with loc mapped to this namespace.
/// </summary>
internal static class AtemText
{
    private static readonly UiTextCatalog Catalog = new(typeof(AtemText).Assembly, "Axicultus.Atem.Localization.Text");

    public static string Get(string area, string key) => Catalog.Get(area, key);

    public static string Format(string area, string key, params object?[] args) => Catalog.Format(area, key, args);
}

/// <summary>An ATEM text in XAML: <c>Content="{loc:Text Area.Key}"</c> (see <see cref="AtemText"/>).</summary>
[MarkupExtensionReturnType(typeof(string))]
public sealed class TextExtension : MarkupExtension
{
    public TextExtension() { }

    public TextExtension(string key) => Key = key;

    /// <summary>"Area.Key".</summary>
    [ConstructorArgument("key")]
    public string Key { get; set; } = "";

    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        int dot = Key.IndexOf('.');
        return dot > 0 ? AtemText.Get(Key[..dot], Key[(dot + 1)..]) : $"[{Key}]";
    }
}
