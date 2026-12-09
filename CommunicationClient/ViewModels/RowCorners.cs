namespace CommunicationClient.ViewModels;

public static class RowCorners
{
    private const double Outer = 20;
    private const double Inner = 4;

    public static CornerRadius For(int index, int count)
    {
        var top = index == 0 ? Outer : Inner;
        var bottom = index == count - 1 ? Outer : Inner;
        return new CornerRadius(top, top, bottom, bottom);
    }
}
