using System;
using UnityEngine;

/// <summary>A short text that is written anew all the time without creating garbage.</summary>
public sealed class DisplayText
{
    private readonly char[] letters = new char[48];
    private int length;

    public static implicit operator ReadOnlySpan<char>(DisplayText text) => new ReadOnlySpan<char>(text.letters, 0, text.length);

    public DisplayText Start()
    {
        length = 0;
        return this;
    }

    public DisplayText Add(char letter)
    {
        if (length < letters.Length)
            letters[length++] = letter;
        return this;
    }

    public DisplayText Add(ReadOnlySpan<char> text)
    {
        foreach (char letter in text)
            Add(letter);
        return this;
    }

    /// <summary>A rounded number, filled up with zeros to the given number of digits.</summary>
    public DisplayText Whole(float value, int digits = 1, bool thousands = false)
    {
        if (!Usable(value))
            return Dashes(digits);
        long number = (long)Math.Round(value, MidpointRounding.AwayFromZero);
        if (number < 0)
            Add('-');
        return Digits(Math.Abs(number), digits, thousands);
    }

    public DisplayText Fraction(float value, int decimals, int digits = 1)
    {
        if (!Usable(value))
            return Dashes(digits).Add('.').Dashes(decimals);
        long scale = 1;
        for (int i = 0; i < decimals; i++)
            scale *= 10;
        long number = (long)Math.Round((double)value * scale, MidpointRounding.AwayFromZero);
        if (number < 0)
            Add('-');
        number = Math.Abs(number);
        return Digits(number / scale, digits, false).Add('.').Digits(number % scale, decimals, false);
    }

    /// <summary>A distance with one decimal, from 100 on without it.</summary>
    public DisplayText Distance(float value) => value < 99.95f ? Fraction(value, 1) : Whole(value);

    /// <summary>A direction from 000 to 359.</summary>
    public DisplayText Degrees(float value) =>
        Usable(value) ? Whole(Mathf.Repeat(Mathf.Round(value), 360f), 3) : Dashes(3);

    public DisplayText Dashes(int count)
    {
        for (int i = 0; i < count; i++)
            Add('-');
        return this;
    }

    private DisplayText Digits(long number, int digits, bool thousands)
    {
        int count = 1;
        long size = 10;
        while (number >= size)
        {
            size *= 10;
            count++;
        }
        for (int i = Mathf.Max(count, digits) - 1; i >= 0; i--)
        {
            long unit = 1;
            for (int k = 0; k < i; k++)
                unit *= 10;
            Add((char)('0' + number / unit % 10));
            if (thousands && i > 0 && i % 3 == 0)
                Add(',');
        }
        return this;
    }

    private static bool Usable(float value) => value > -1e9f && value < 1e9f;
}
