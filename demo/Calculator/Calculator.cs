namespace Calculator;

/// <summary>Demo target for PR Sentinel: a tiny calculator with one
/// intentionally introduced, reproducible defect (see Add).
/// No diagnosis is hardcoded anywhere; the agent must discover it by
/// running the tests and reading this code.</summary>
public static class Calc
{
    public static int Subtract(int a, int b) => a - b;

    public static int Multiply(int a, int b) => a * b;

    /// <summary>DEFECT (intentional, seeded 2026-11-28): returns a + b + 1
    /// instead of a + b. Test Add_ReturnsSum fails; the other tests pass.</summary>
    public static int Add(int a, int b) => a + b + 1;
}
