namespace Pipely.Domain.Settings;

/// <summary>Instance-wide settings an Admin can change at runtime, stored as key/value pairs.</summary>
public sealed class AppSetting
{
    public const string RetentionDays = "retention.days";
    public const int DefaultRetentionDays = 30;

    private AppSetting() { }

    public string Key { get; private set; } = string.Empty;
    public string Value { get; private set; } = string.Empty;

    public static AppSetting Create(string key, string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        return new AppSetting { Key = key, Value = value };
    }

    public void Update(string value) => Value = value;
}
