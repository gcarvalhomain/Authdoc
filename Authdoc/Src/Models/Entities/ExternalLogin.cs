namespace Authdoc.Models.Entities;

// A sign-in identity from another provider (only Microsoft for now), linked to one user.
public class ExternalLogin
{
    public const string MicrosoftProvider = "Microsoft";
    public const int ProviderMaxLength = 20;
    public const int ProviderKeyMaxLength = 100;

    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public User User { get; set; } = null!;
    public string Provider { get; set; } = string.Empty;
    // The person at the provider. For Microsoft it is "{tid}:{oid}", never the email: the email can change.
    public string ProviderKey { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
}
