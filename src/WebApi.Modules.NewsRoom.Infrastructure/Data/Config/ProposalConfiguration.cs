using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using soft.square.net.WebApi.Modules.NewsRoom.Core.ProposalAggregate;

namespace soft.square.net.WebApi.Modules.NewsRoom.Infrastructure.Data.Config;

/// <summary>The lengths other mappings share.</summary>
public static class DataSchemaConstants
{
    public const int UserIdLength = 128;
}

/// <summary>
/// The table <c>proposals</c>. Optional strings are nullable columns, since Oracle stores "" as null. The form values are
/// unbounded JSON, whose column type on Oracle is set in <see cref="NewsRoomDbContext"/> (a default Oracle string column
/// holds 2000 characters).
/// </summary>
internal sealed class ProposalConfiguration : IEntityTypeConfiguration<Proposal>
{
    public void Configure(EntityTypeBuilder<Proposal> builder)
    {
        builder.ToTable("proposals");
        builder.HasKey(p => p.Id);

        builder.Property(p => p.TenantId).HasMaxLength(64).IsRequired();
        builder.Property(p => p.AuthorId).HasMaxLength(DataSchemaConstants.UserIdLength).IsRequired();
        builder.Property(p => p.UnitPath).HasMaxLength(Proposal.UnitPathMaxLength).IsRequired();
        builder.Property(p => p.Title).HasMaxLength(Proposal.TitleMaxLength);
        builder.Property(p => p.ValuesJson).IsRequired();
        builder.Property(p => p.CategoryList).HasMaxLength(Proposal.CategoryListMaxLength);
        builder.Ignore(p => p.SuggestedCategories);
        builder.Ignore(p => p.IsEditable);
        builder.Property(p => p.DecidedBy).HasMaxLength(DataSchemaConstants.UserIdLength);
        builder.Property(p => p.DecisionNote).HasMaxLength(Proposal.NoteMaxLength);
        builder.Property(p => p.Version).IsConcurrencyToken();

        // "My proposals" and the moderation queue. The unit filter is a substring of the path, so the path has no index.
        builder.HasIndex(p => new { p.TenantId, p.AuthorId });
        builder.HasIndex(p => new { p.TenantId, p.State });
    }
}
