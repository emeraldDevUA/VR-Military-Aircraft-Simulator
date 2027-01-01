using System;

/// <summary>The up-front display: four lines of twenty green letters. The page is 600 units wide.</summary>
public static class UpFrontPage
{
    private const int Columns = 20;
    private const float Step = 28.4f;
    private const float LetterHeight = 32f;
    private const float LineStep = 47f;

    public static void Draw(DisplayPen pen, DisplayData data, float height)
    {
        pen.Clear();
        pen.Color = DisplayColors.PanelBackground;
        pen.FillRect(0f, 0f, DisplaySurface.PageWidth, height);
        pen.Color = DisplayColors.PanelGreen;

        bool typing = data.Entry.Length > 0;
        Mark(pen, typing ? 2 : 0);

        int seconds = data.Clock;
        Write(pen, 0, 1, "UHF 1");
        Write(pen, 0, 7, "12");
        Diamond(pen, 0, 9);
        Write(pen, 0, 12, pen.Write.Start().Whole(seconds / 3600, 2).Add(':').Whole(seconds / 60 % 60, 2).Add(':').Whole(seconds % 60, 2));

        Write(pen, 1, 1, "VHF");
        Write(pen, 1, 8, "5");
        Diamond(pen, 1, 9);
        Write(pen, 1, 11, "W000° 000");

        Write(pen, 2, 1, "STPS");
        if (typing)
            Write(pen, 2, 7, pen.Write.Start().Add(data.Entry).Add('_'));
        else
            Write(pen, 2, data.ActiveWaypoint < 9 ? 7 : 6, data.HasWaypoint ? pen.Write.Start().Whole(data.ActiveWaypoint + 1).Add(' ').Add('A') : pen.Write.Start().Add('-'));
        if (!typing && data.HasWaypoint)
            Diamond(pen, 2, 8);
        Write(pen, 2, 12, "TCN 120X");

        if (data.Message.Length > 0)
        {
            Write(pen, 3, 1, data.Message);
            return;
        }
        Write(pen, 3, 1, "IFF");
        Write(pen, 3, 6, "····");
        Write(pen, 3, 16, "2642");
    }

    private static void Write(DisplayPen pen, int line, int column, ReadOnlySpan<char> text)
    {
        foreach (char letter in text)
            pen.Letter(letter, X(column++), Y(line), LetterHeight);
    }

    private static void Mark(DisplayPen pen, int line) =>
        pen.Triangle(X(0) - 7f, Y(line) - 11f, X(0) + 11f, Y(line), X(0) - 7f, Y(line) + 11f, true);

    private static void Diamond(DisplayPen pen, int line, int column)
    {
        float x = X(column);
        float y = Y(line);
        pen.Triangle(x - 9f, y, x, y - 13f, x + 9f, y, true);
        pen.Triangle(x + 9f, y, x, y + 13f, x - 9f, y, true);
    }

    private static float X(int column) => (column - (Columns - 1) * 0.5f) * Step;

    private static float Y(int line) => (1.5f - line) * LineStep;
}
