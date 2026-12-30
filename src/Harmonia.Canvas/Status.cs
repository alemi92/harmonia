namespace Harmonia.Canvas;

/// <summary>Which of Rapid SCADA's values may be trusted. Every reader in Harmonia asks here, so that there is one answer.</summary>
public static class Status
{
    public const int Undefined = 0, Archival = 2, FormulaError = 3, Unreliable = 4;
    /// <summary>For a value of now. Rapid SCADA keeps the last value of a dead sensor and marks it Unreliable. After a restart it brings back old values and marks them Archival. Both have a value, and neither says what is true now.</summary>
    public static bool Live(int status) => status > 0 && status is not (Archival or FormulaError or Unreliable);
    /// <summary>For a value from history. Archival is right there, because that's what history is made of.</summary>
    public static bool Past(int status) => status > 0 && status is not (FormulaError or Unreliable);
}
