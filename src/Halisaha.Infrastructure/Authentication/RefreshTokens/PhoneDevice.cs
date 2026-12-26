namespace Halisaha.Infrastructure.Authentication.RefreshTokens;

/// <summary>Bildirim isteyen telefon. Oturumun satırına bağlı ve onunla silinir; bir oturumun bir telefonu var.</summary>
internal sealed class PhoneDevice
{
    // EF için.
    private PhoneDevice()
    {
        Address = "";
        KeyHash = [];
    }

    public PhoneDevice(Guid familyId, string address, byte[] keyHash, DateTimeOffset createdAt)
    {
        FamilyId = familyId;
        Address = address;
        KeyHash = keyHash;
        CreatedAt = createdAt;
    }

    public Guid FamilyId { get; private set; }

    /// <summary>Firebase'in telefona verdiği adres. Sinyal göndermek için düz durmak zorunda; tek başına bildirim okutmaz.</summary>
    public string Address { get; private set; }

    /// <summary>Telefonun anahtarının özeti: tablo sızsa bile kimsenin bildirimi okunamaz.</summary>
    public byte[] KeyHash { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }
}
