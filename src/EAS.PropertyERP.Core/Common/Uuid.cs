namespace EAS.PropertyERP.Core.Common;

/// <summary>All entity ids are UUID v7 generated in the app (time-ordered, index friendly).</summary>
public static class Uuid
{
    public static Guid New() => Guid.CreateVersion7();
}
