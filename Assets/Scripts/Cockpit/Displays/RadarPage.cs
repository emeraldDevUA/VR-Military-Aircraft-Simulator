using UnityEngine;

/// <summary>FCR: the radar picture. Left to right is the angle, bottom to top the distance.</summary>
public static class RadarPage
{
    private const float HalfWidth = 232f;
    private const float Bottom = -226f;
    private const float Top = 206f;
    private const float Middle = (Bottom + Top) * 0.5f;
    private const float SweepSeconds = 2f;

    public static void Draw(DisplayPen pen, DisplayData data)
    {
        Grid(pen);
        Horizon(pen, data.Flight.PitchDegrees, data.Flight.RollDegrees);
        Antenna(pen, data.Time);
        if (data.Contacts != null)
        {
            for (int i = 0; i < data.Contacts.Length; i++)
            {
                if (i != data.Target)
                    Contact(pen, data, data.Contacts[i], false);
            }
        }

        pen.Color = DisplayColors.Pink;
        pen.Text("TWS", -290f, 280f, 24f, DisplayPen.Align.Left);
        pen.Color = DisplayColors.White;
        pen.Text("A6", -267f, Middle, 23f);
        if (data.TryGetTarget(out RadarContact target))
        {
            Contact(pen, data, target, true);
            TargetData(pen, data, target);
        }
        else
        {
            pen.Text("NO TARGET", 0f, 280f, 24f);
        }
    }

    private static void Grid(DisplayPen pen)
    {
        pen.Use(DisplayColors.DarkGreen, 3f);
        for (int i = 1; i < 4; i++)
        {
            float y = Mathf.Lerp(Bottom, Top, i * 0.25f);
            pen.Line(-HalfWidth, y, HalfWidth, y);
        }
        for (int i = -1; i <= 1; i++)
            pen.Line(i * HalfWidth * 0.5f, Bottom, i * HalfWidth * 0.5f, Top);

        pen.Use(DisplayColors.Green, 3.6f);
        pen.Rect(0f, Middle, HalfWidth * 2f, Top - Bottom);
        for (int i = 1; i < 4; i++)
        {
            float y = Mathf.Lerp(Bottom, Top, i * 0.25f);
            pen.Line(-HalfWidth, y, -HalfWidth + 15f, y);
            pen.Line(HalfWidth - 15f, y, HalfWidth, y);
        }
        for (int i = -2; i <= 2; i++)
            pen.Line(i * HalfWidth / 3f, Bottom, i * HalfWidth / 3f, Bottom + (i == 0 ? 20f : 13f));
    }

    /// <summary>The jet's own attitude, 3 units per degree of pitch.</summary>
    private static void Horizon(DisplayPen pen, float pitch, float roll)
    {
        pen.MoveTo(0f, Middle, roll);
        float y = Mathf.Clamp(-pitch * 3f, -120f, 120f);
        pen.Use(DisplayColors.Blue, 4f);
        for (int side = -1; side <= 1; side += 2)
        {
            pen.Line(34f * side, y, 124f * side, y);
            pen.Line(34f * side, y, 34f * side, y - 13f);
        }
        pen.Home();
    }

    private static void Antenna(DisplayPen pen, float time)
    {
        float x = Mathf.Lerp(-HalfWidth, HalfWidth, Mathf.PingPong(time / SweepSeconds, 1f));
        pen.Color = DisplayColors.Blue;
        pen.Triangle(x - 9f, Bottom - 15f, x + 9f, Bottom - 15f, x, Bottom - 2f, true);
    }

    private static void Contact(DisplayPen pen, DisplayData data, RadarContact contact, bool chosen)
    {
        if (!data.Sees(contact, out float range, out float azimuth))
            return;
        float x = azimuth / DisplayData.RadarCoverage * HalfWidth;
        float y = Mathf.Lerp(Bottom, Top, range / data.RadarRangeNm);
        pen.Use(chosen ? DisplayColors.Yellow : DisplayColors.White, 3.6f);
        pen.MoveTo(x, y, data.Flight.HeadingDegrees - contact.HeadingDegrees);
        pen.Triangle(-10f, -10f, 10f, -10f, 0f, 14f, true);
        if (chosen)
        {
            pen.Circle(0f, 0f, 22f);
            pen.Line(0f, 22f, 0f, 30f);
        }
        pen.Home();

        // Height in thousands of feet, below the symbol unless that would leave the picture.
        float numberY = y - (chosen ? 44f : 28f);
        if (numberY < Bottom + 14f)
            numberY = y + (chosen ? 44f : 28f);
        pen.Text(pen.Write.Start().Whole(contact.AltitudeFeet / 1000f), Mathf.Clamp(x, 18f - HalfWidth, HalfWidth - 18f), numberY, 20f);
    }

    private static void TargetData(DisplayPen pen, DisplayData data, RadarContact target)
    {
        data.Locate(target.NorthNm, target.EastNm, out float bearing, out float range);
        pen.Color = DisplayColors.Yellow;
        pen.Text(target.Identifier, 0f, 280f, 24f);
        pen.Color = DisplayColors.White;
        pen.Text(pen.Write.Start().Degrees(bearing).Add("°/").Distance(range), 292f, 280f, 24f, DisplayPen.Align.Right);

        // Which side of the target points here: 0 is its tail, 18 its nose.
        float aspect = Mathf.DeltaAngle(target.HeadingDegrees, bearing);
        int tens = Mathf.RoundToInt(Mathf.Abs(aspect) / 10f);
        DisplayText text = pen.Write.Start().Whole(tens);
        if (tens > 0 && tens < 18)
            text.Add(aspect > 0f ? 'L' : 'R');
        pen.Text(text, -186f, 236f, 24f);
        pen.Text(pen.Write.Start().Degrees(target.HeadingDegrees).Add('°'), -62f, 236f, 24f);
        pen.Text(pen.Write.Start().Whole(target.SpeedKnots), 62f, 236f, 24f);
        float closing = Mathf.Round(data.ClosingSpeed(target) / 10f) * 10f;
        pen.Text((closing > 0f ? pen.Write.Start().Add('+') : pen.Write.Start()).Whole(closing), 186f, 236f, 24f);

        float y = Mathf.Lerp(Bottom, Top, Mathf.Clamp01(range / data.RadarRangeNm));
        pen.Use(DisplayColors.White, 3.8f);
        pen.Line(HalfWidth - 16f, y + 9f, HalfWidth - 3f, y);
        pen.Line(HalfWidth - 16f, y - 9f, HalfWidth - 3f, y);
    }
}
