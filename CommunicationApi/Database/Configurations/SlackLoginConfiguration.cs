using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CommunicationApi.Database.Configurations;

public class SlackLoginConfiguration : IEntityTypeConfiguration<SlackLogin>
{
    public void Configure(EntityTypeBuilder<SlackLogin> builder)
    {
        builder.HasKey(x => x.UserId);
        builder.HasOne<User>().WithOne().HasForeignKey<SlackLogin>(x => x.UserId);
        builder.HasIndex(x => new { x.TeamId, x.SlackUserId }).IsUnique();
    }
}
