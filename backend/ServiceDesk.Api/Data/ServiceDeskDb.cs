using Microsoft.EntityFrameworkCore;

namespace ServiceDesk.Api.Data;

public class ServiceDeskDb(DbContextOptions<ServiceDeskDb> options) : DbContext(options)
{
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Agent> Agents => Set<Agent>();
    public DbSet<AgentSkill> AgentSkills => Set<AgentSkill>();
    public DbSet<Ticket> Tickets => Set<Ticket>();
    public DbSet<TicketEvent> TicketEvents => Set<TicketEvent>();
    public DbSet<Comment> Comments => Set<Comment>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<KbArticle> KbArticles => Set<KbArticle>();
    public DbSet<BotSession> BotSessions => Set<BotSession>();
    public DbSet<AppSetting> Settings => Set<AppSetting>();

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        // Enums are stored as readable strings ('P1', 'Critical', ...) – friendlier for SQL reporting.
        builder.Properties<Enum>().HaveConversion<string>().HaveMaxLength(32);
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Customer>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.Industry).HasMaxLength(100);
            e.Property(x => x.ContactName).HasMaxLength(100);
        });

        b.Entity<Agent>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.AvatarColor).HasMaxLength(16);
            e.HasOne(x => x.Manager).WithMany().HasForeignKey(x => x.ManagerId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Skills).WithOne().HasForeignKey(s => s.AgentId);
        });

        b.Entity<AgentSkill>().HasKey(x => new { x.AgentId, x.Category });

        b.Entity<Ticket>(e =>
        {
            e.Property(x => x.Number).HasMaxLength(20);
            e.HasIndex(x => x.Number).IsUnique();
            e.Property(x => x.Title).HasMaxLength(200);
            e.Property(x => x.TriageEngine).HasMaxLength(20);
            e.HasIndex(x => x.Status);
            e.HasIndex(x => new { x.AssigneeId, x.Status });
            e.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Assignee).WithMany().HasForeignKey(x => x.AssigneeId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.EscalatedTo).WithMany().HasForeignKey(x => x.EscalatedToId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Events).WithOne().HasForeignKey(x => x.TicketId);
            e.HasMany(x => x.Comments).WithOne().HasForeignKey(x => x.TicketId);
        });

        b.Entity<TicketEvent>(e =>
        {
            e.Property(x => x.Type).HasMaxLength(32);
            e.Property(x => x.Actor).HasMaxLength(100);
            e.HasIndex(x => new { x.TicketId, x.CreatedAt });
        });

        b.Entity<Comment>(e =>
        {
            e.Property(x => x.Author).HasMaxLength(100);
            e.Property(x => x.AuthorType).HasMaxLength(20);
        });

        b.Entity<Notification>(e =>
        {
            e.HasIndex(x => x.CreatedAt);
            e.HasOne(x => x.Recipient).WithMany().HasForeignKey(x => x.RecipientId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Ticket).WithMany().HasForeignKey(x => x.TicketId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<KbArticle>(e => e.Property(x => x.Title).HasMaxLength(200));

        b.Entity<BotSession>(e => e.HasIndex(x => x.Outcome));

        b.Entity<AppSetting>(e =>
        {
            e.HasKey(x => x.Key);
            e.Property(x => x.Key).HasMaxLength(64);
        });
    }
}
