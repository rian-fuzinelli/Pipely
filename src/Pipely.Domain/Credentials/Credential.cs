namespace Pipely.Domain.Credentials;

/// <summary>Secret material is stored encrypted; the plain value never leaves the infrastructure layer.</summary>
public sealed class Credential
{
    private Credential() { }

    public Guid Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string Type { get; private set; } = string.Empty;
    public string EncryptedData { get; private set; } = string.Empty;
    public Guid CreatedBy { get; private set; }

    public static Credential Create(string name, string type, string encryptedData, Guid createdBy)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(type);
        ArgumentException.ThrowIfNullOrWhiteSpace(encryptedData);
        return new Credential
        {
            Id = Guid.CreateVersion7(),
            Name = name.Trim(),
            Type = type,
            EncryptedData = encryptedData,
            CreatedBy = createdBy,
        };
    }

    public void Update(string name, string encryptedData)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(encryptedData);
        Name = name.Trim();
        EncryptedData = encryptedData;
    }
}
