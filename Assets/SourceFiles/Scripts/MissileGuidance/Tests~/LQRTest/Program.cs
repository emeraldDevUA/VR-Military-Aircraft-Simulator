using System;
using System.Globalization;

class Program
{
    static int Main()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        CorrectnessTests.Run();
        Console.WriteLine(T.Failed == 0 ? "\nAll checks passed" : $"\nFailed checks: {T.Failed}");
        return T.Failed == 0 ? 0 : 1;
    }
}

static class T
{
    public static int Failed;

    public static void Check(string name, bool ok, string info = "")
    {
        Console.WriteLine($"  [{(ok ? "OK" : "FAIL")}] {name}  {info}");
        if (!ok) Failed++;
    }
}
