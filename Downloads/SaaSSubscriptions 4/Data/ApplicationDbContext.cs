using Microsoft.EntityFrameworkCore;
using SaaSSubscriptions.Models;

namespace SaaSSubscriptions.Data;

public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
    : DbContext(options)
{
    public DbSet<Client> Clients => Set<Client>();
    public DbSet<Tariff> Tariffs => Set<Tariff>();
    public DbSet<Subscription> Subscriptions => Set<Subscription>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<StatusHistory> StatusHistories => Set<StatusHistory>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<AllowedIp> AllowedIps => Set<AllowedIp>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Client>()
            .HasKey(x => x.Id);

        modelBuilder.Entity<Tariff>()
            .HasKey(x => x.Id);

        modelBuilder.Entity<Tariff>()
            .Property(x => x.Price)
            .HasPrecision(12, 2);

        modelBuilder.Entity<Subscription>()
            .HasIndex(x => x.ClientId)
            .IsUnique();

        modelBuilder.Entity<Subscription>()
            .HasOne(x => x.Client)
            .WithOne(x => x.Subscription)
            .HasForeignKey<Subscription>(x => x.ClientId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Subscription>()
            .HasOne(x => x.Tariff)
            .WithMany(x => x.Subscriptions)
            .HasForeignKey(x => x.TariffId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Subscription>()
            .HasOne(x => x.PendingTariff)
            .WithMany()
            .HasForeignKey(x => x.PendingTariffId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Payment>()
            .Property(x => x.Amount)
            .HasPrecision(12, 2);

        modelBuilder.Entity<Payment>()
            .HasIndex(x => x.ExternalId)
            .IsUnique();

        modelBuilder.Entity<Payment>()
            .HasOne(x => x.Client)
            .WithMany(x => x.Payments)
            .HasForeignKey(x => x.ClientId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Payment>()
            .HasOne(x => x.Subscription)
            .WithMany(x => x.Payments)
            .HasForeignKey(x => x.SubscriptionId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<Notification>()
            .HasIndex(x => new { x.SubscriptionId, x.Type, x.DueDate })
            .IsUnique();

        modelBuilder.Entity<AllowedIp>()
            .HasIndex(x => x.IpAddress)
            .IsUnique();

        modelBuilder.Entity<AllowedIp>()
            .HasOne(x => x.Client)
            .WithMany(x => x.AllowedIps)
            .HasForeignKey(x => x.ClientId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<StatusHistory>()
            .HasOne(x => x.Subscription)
            .WithMany(x => x.StatusHistory)
            .HasForeignKey(x => x.SubscriptionId);

        modelBuilder.Entity<Notification>()
            .HasOne(x => x.Subscription)
            .WithMany(x => x.Notifications)
            .HasForeignKey(x => x.SubscriptionId);
    }
}
