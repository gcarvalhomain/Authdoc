using Authdoc.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace Authdoc.Data;

public class ManagerDbContext : DbContext
{
    public ManagerDbContext(DbContextOptions<ManagerDbContext> options) : base(options)
    {
    }

    public DbSet<User> Users { get; set; }
    public DbSet<Document> Documents { get; set; }
    public DbSet<RefreshToken> RefreshTokens { get; set; }
    public DbSet<ExternalLogin> ExternalLogins { get; set; }
    public DbSet<MicrosoftSignIn> MicrosoftSignIns { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<User>().Property(u => u.CreatedAt).HasDefaultValueSql("getutcdate()");

        modelBuilder.Entity<User>(entity =>
        {
            entity.Property(u => u.Name)
                .HasMaxLength(User.NameMaxLength)
                .IsRequired();

            entity.Property(u => u.Email)
                .HasMaxLength(254)
                .IsRequired();

            entity.HasIndex(u => u.Email)
                .IsUnique();

            entity.Property(u => u.SecurityStamp)
                .HasDefaultValueSql("newid()"); // It gives each existing user a different stamp when the migration adds the column.
        });
        modelBuilder.Entity<Document>(entity =>
        {
            entity.Property(d => d.Country)
                .HasMaxLength(Document.CountryMaxLength)
                .IsRequired();

            entity.Property(d => d.Type)
                .HasMaxLength(Document.TypeMaxLength)
                .IsRequired();

            entity.Property(d => d.Name)
                .HasMaxLength(Document.NameMaxLength)
                .IsRequired();

            entity.Property(d => d.Number)
                .HasMaxLength(Document.NumberMaxLength)
                .IsRequired();

            entity.Property(d => d.Description)
                .HasMaxLength(Document.DescriptionMaxLength);

            entity.Property(d => d.FileName)
                .HasMaxLength(Document.FileNameMaxLength);

            entity.Property(d => d.FileContentType)
                .HasMaxLength(Document.FileContentTypeMaxLength);

            entity.HasOne(d => d.Owner)
                .WithMany()
                .HasForeignKey(d => d.OwnerId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<RefreshToken>(entity =>
        {
            entity.Property(t => t.TokenHash)
                .HasMaxLength(64)
                .IsRequired();

            entity.HasIndex(t => t.TokenHash)
                .IsUnique();

            entity.Property(t => t.RevokedAt)
                .IsConcurrencyToken(); // It makes the revoke fail when another request revoked the same token first.

            entity.HasOne(t => t.User)
                .WithMany()
                .HasForeignKey(t => t.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<ExternalLogin>(entity =>
        {
            entity.Property(l => l.Provider)
                .HasMaxLength(ExternalLogin.ProviderMaxLength)
                .IsRequired();

            entity.Property(l => l.ProviderKey)
                .HasMaxLength(ExternalLogin.ProviderKeyMaxLength)
                .IsRequired();

            entity.Property(l => l.CreatedAt).HasDefaultValueSql("getutcdate()");

            // One identity at the provider belongs to one user only.
            entity.HasIndex(l => new { l.Provider, l.ProviderKey })
                .IsUnique();

            entity.HasOne(l => l.User)
                .WithMany(u => u.ExternalLogins)
                .HasForeignKey(l => l.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<MicrosoftSignIn>(entity =>
        {
            entity.Property(s => s.StateHash)
                .HasMaxLength(MicrosoftSignIn.HashLength)
                .IsRequired();

            entity.HasIndex(s => s.StateHash)
                .IsUnique();

            entity.Property(s => s.BrowserBindingHash)
                .HasMaxLength(MicrosoftSignIn.HashLength)
                .IsRequired();

            entity.Property(s => s.Nonce)
                .HasMaxLength(MicrosoftSignIn.RandomValueMaxLength)
                .IsRequired();

            entity.Property(s => s.CodeVerifier)
                .HasMaxLength(MicrosoftSignIn.RandomValueMaxLength)
                .IsRequired();

            entity.Property(s => s.ResultCodeHash)
                .HasMaxLength(MicrosoftSignIn.HashLength);

            entity.HasIndex(s => s.ResultCodeHash)
                .IsUnique()
                .HasFilter("[ResultCodeHash] IS NOT NULL"); // Many attempts have no result yet.

            entity.Property(s => s.PendingProviderKey)
                .HasMaxLength(ExternalLogin.ProviderKeyMaxLength);

            entity.Property(s => s.PendingEmail)
                .HasMaxLength(254);

            // They make a second use of the same attempt or result fail when two requests use it at the same moment.
            entity.Property(s => s.UsedAt)
                .IsConcurrencyToken();

            entity.Property(s => s.ResultUsedAt)
                .IsConcurrencyToken();
        });
    }
}