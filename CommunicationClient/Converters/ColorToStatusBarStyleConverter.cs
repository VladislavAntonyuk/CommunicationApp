using System.Globalization;
using CommunityToolkit.Maui.Converters;
using CommunityToolkit.Maui.Core;

namespace CommunicationClient.Converters;

public class ColorToStatusBarStyleConverter : BaseConverterOneWay<Color, StatusBarStyle>
{
    public override StatusBarStyle DefaultConvertReturnValue { get; set; } = StatusBarStyle.Default;

    public override StatusBarStyle ConvertFrom(Color value, CultureInfo? culture) =>
        value.GetLuminosity() > 0.5f ? StatusBarStyle.DarkContent : StatusBarStyle.LightContent;
}
