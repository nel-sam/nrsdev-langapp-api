namespace Models;

/// <summary>
/// How one app builds study sessions; mirrors the app's StudyMix in
/// nrs_flutter_lib. Serialized camelCase, the shape StudyMix.tryParse reads.
/// The app validates every value and keeps its own tuning if any is bad.
/// </summary>
public sealed class StudyMixSettings
{
    public int Size { get; set; }
    public double LearningShare { get; set; }
    public double NewShare { get; set; }
    public double MasteredShare { get; set; }
    public StudyWeightsSettings Weights { get; set; } = new();
    public StudyOrderSettings Order { get; set; } = new();
    public RustinessSettings Rustiness { get; set; } = new();
}

public sealed class StudyWeightsSettings
{
    public double Base { get; set; }
    public double PerMiss { get; set; }
    public double PerDay { get; set; }
    public double MaxDays { get; set; }
    public double NeutralMisses { get; set; }
    public double NeutralDays { get; set; }
}

public sealed class StudyOrderSettings
{
    public bool Bookends { get; set; }
    public double NewSpan { get; set; }
}

public sealed class RustinessSettings
{
    public int ImperfectInARow { get; set; }
    public int DropTo { get; set; }
}

/// <summary>
/// Each app's <see cref="StudyMixSettings"/>, keyed by the app's identifier
/// (nalelu, handrills, navika), from the "StudyMix" configuration section.
/// </summary>
public sealed class StudyMixOptions() : Dictionary<string, StudyMixSettings>(StringComparer.OrdinalIgnoreCase)
{
    public const string SectionName = "StudyMix";
}
