using Microsoft.EntityFrameworkCore;
using WhisparrSync.Callback;
using WhisparrSync.ChangedIds;
using WhisparrSync.Connection;
using WhisparrSync.Deleting;
using WhisparrSync.Linking;
using WhisparrSync.Paths;
using WhisparrSync.Research;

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

        modelBuilder.Entity<DownloadedFileEntity>(file =>
        {
            file.ToTable(DownloadedFileSchema.TableName);
            file.HasKey(f => new { f.RemoteId, f.Path });
            file.Property(f => f.RemoteId).HasColumnName("remote_id");
            file.Property(f => f.Path).HasColumnName("path");
            file.Property(f => f.VideoId).HasColumnName("video_id");
            file.Property(f => f.FileId).HasColumnName("file_id");
            file.Property(f => f.DriveFolderNumber).HasColumnName("drive_folder_number");
            file.Property(f => f.LibraryFolderNumber).HasColumnName("library_folder_number");
            file.Property(f => f.IsGone).HasColumnName("is_gone");
            file.Property(f => f.IsKept).HasColumnName("is_kept");
        });

        modelBuilder.Entity<DownloadedMovieEntity>(movie =>
        {
            movie.ToTable(DownloadedMovieSchema.TableName);
            movie.HasKey(m => m.Key);
            movie.Property(m => m.Key).HasColumnName("movie_key");
            movie.Property(m => m.ForeignId).HasColumnName("foreign_id");
            movie.Property(m => m.TmdbId).HasColumnName("tmdb_id");
            movie.Property(m => m.Instance).HasColumnName("instance");
            movie.Property(m => m.InstanceId).HasColumnName("instance_id");
            movie.Property(m => m.AwaitsDetails).HasColumnName("awaits_details");
        });

        modelBuilder.Entity<DeletedSceneEntity>(scene =>
        {
            scene.ToTable(DeletedSceneSchema.TableName);
            scene.HasKey(s => s.RemoteId);
            scene.Property(s => s.RemoteId).HasColumnName("remote_id");
            scene.Property(s => s.DeletedAtUtcTicks).HasColumnName("deleted_at_utc_ticks");
        });

        modelBuilder.Entity<FileToResearchEntity>(file =>
        {
            file.ToTable(FileToResearchSchema.TableName);
            file.HasKey(f => f.FileId);

            // Cove's own key of the file, which this table does not generate.
            file.Property(f => f.FileId).HasColumnName("file_id").ValueGeneratedNever();
            file.Property(f => f.SceneToLink).HasColumnName("scene_to_link");
        });

        modelBuilder.Entity<LinkedSceneEntity>(scene =>
        {
            scene.ToTable(LinkedSceneSchema.TableName);
            scene.HasKey(s => new { s.RemoteId, s.VideoId });
            scene.Property(s => s.RemoteId).HasColumnName("remote_id");
            scene.Property(s => s.VideoId).HasColumnName("video_id");
        });

        modelBuilder.HasDbFunction(() => StoredPath.Upper(""))
            .HasName("upper").IsBuiltIn().IsNullable(false);
    }

    protected override void DefineMigrations()
    {
        Migration(WhisparrCredentialSchema.Migration001Name, WhisparrCredentialSchema.Migration001UpSql);
        Migration(WhisparrSecretSchema.Migration002Name, WhisparrSecretSchema.Migration002UpSql);
        Migration(ListedPerformerSchema.Migration003Name, ListedPerformerSchema.Migration003UpSql);
        Migration(DownloadedFileSchema.Migration005Name, DownloadedFileSchema.Migration005UpSql);
        Migration(DeletedSceneSchema.Migration006Name, DeletedSceneSchema.Migration006UpSql);
        Migration(FileToResearchSchema.Migration007Name, FileToResearchSchema.Migration007UpSql);
        Migration(LinkedSceneSchema.Migration008Name, LinkedSceneSchema.Migration008UpSql);
        Migration(DownloadedMovieSchema.Migration009Name, DownloadedMovieSchema.Migration009UpSql);
    }
}
