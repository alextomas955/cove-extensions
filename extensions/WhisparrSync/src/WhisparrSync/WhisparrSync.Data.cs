using Microsoft.EntityFrameworkCore;
using WhisparrSync.Callback;
using WhisparrSync.Connection;
using WhisparrSync.Linking;
using WhisparrSync.Paths;

namespace WhisparrSync;

// Cove calls DefineMigrations repeatedly after clearing the list, so it must stay deterministic and
// free of side effects.
public sealed partial class WhisparrSync
{
    public override void ConfigureModel(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<WhisparrCredentialEntity>(credential =>
        {
            credential.ToTable(WhisparrCredentialSchema.TableName);
            credential.HasKey(c => c.Name);
            credential.Property(c => c.Name).HasColumnName("name");
            credential.Property(c => c.ApiKey).HasColumnName("api_key");
            credential.Property(c => c.Address).HasColumnName("address");
            credential.Property(c => c.UpdatedAtUtcTicks).HasColumnName("updated_at_utc_ticks");
        });

        modelBuilder.Entity<WhisparrSecretEntity>(secret =>
        {
            secret.ToTable(WhisparrSecretSchema.TableName);
            secret.HasKey(s => s.Name);
            secret.Property(s => s.Name).HasColumnName("name");
            secret.Property(s => s.Secret).HasColumnName("secret");
            secret.Property(s => s.UpdatedAtUtcTicks).HasColumnName("updated_at_utc_ticks");
        });

        modelBuilder.Entity<ListedPerformerEntity>(performer =>
        {
            performer.ToTable(ListedPerformerSchema.TableName);
            performer.HasKey(p => p.ForeignId);
            performer.Property(p => p.ForeignId).HasColumnName("foreign_id");
            performer.Property(p => p.Entry).HasColumnName("entry");
        });

        modelBuilder.Entity<NewReleasesPerformerEntity>(performer =>
        {
            performer.ToTable(NewReleasesPerformerSchema.TableName);
            performer.HasKey(p => p.ForeignId);
            performer.Property(p => p.ForeignId).HasColumnName("foreign_id");
            performer.Property(p => p.EntityId).HasColumnName("entity_id");
        });

        modelBuilder.HasDbFunction(() => StoredPath.Upper(""))
            .HasName("upper").IsBuiltIn().IsNullable(false);
    }

    protected override void DefineMigrations()
    {
        Migration(WhisparrCredentialSchema.Migration001Name, WhisparrCredentialSchema.Migration001UpSql);
        Migration(WhisparrSecretSchema.Migration002Name, WhisparrSecretSchema.Migration002UpSql);
        Migration(ListedPerformerSchema.Migration003Name, ListedPerformerSchema.Migration003UpSql);
        Migration(NewReleasesPerformerSchema.Migration004Name, NewReleasesPerformerSchema.Migration004UpSql);
    }
}
