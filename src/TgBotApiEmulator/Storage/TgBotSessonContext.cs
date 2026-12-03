using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query.SqlExpressions;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using TgBotApiEmulator.Contracts;
using TgBotApiEmulator.Storage.Contracts.Entities;

namespace TgBotApiEmulator.Storage;

internal sealed class TgBotSessionContext(DbContextOptions<TgBotSessionContext> options)
    : DbContext(options)
{
    private readonly JsonSerializerOptions _jsonSerializerOptions = new();

    public DbSet<TgBot>? TgBots { get; set; }

    public DbSet<TgBotSettings>? TgBotSettings { get; set; }

    public DbSet<TgSession>? TgSessions { get; set; }

    public DbSet<TgSessionRecord>? TgSessionRawRecords { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<TgSessionRecord>();//.ToTable("TgSessionRawRecord");
        modelBuilder.Entity<TgSessionBotActionRecord>();
        modelBuilder.Entity<TgSessionServerResponseRecord>();
        modelBuilder.Entity<TgSessionUpdateRecord>();

        modelBuilder
            .Entity<TgSessionUpdateRecord>()
            .HasIndex(e => e.UpdateId);

        modelBuilder
            .Entity<TgSessionRecord>()
            .HasDiscriminator<int>("Type")
            .HasValue<TgSessionBotActionRecord>(1)
            .HasValue<TgSessionServerResponseRecord>(2)
            .HasValue<TgSessionUpdateRecord>(3);

        modelBuilder
            .Entity<TgSessionRecord>()
            .HasOne(e => e.Parent)
            .WithMany(e => e.Children)
            .HasForeignKey(e => e.ParentId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder
            .Entity<TgSessionBotActionRecord>()
            .Property(e => e.Headers)
            .HasConversion(
                v => JsonSerializer.Serialize(v, _jsonSerializerOptions),
                v => JsonSerializer.Deserialize<Dictionary<string, string>>(v, _jsonSerializerOptions));

        modelBuilder.Entity<TgSessionRecord>().Property(e => e.Id).ValueGeneratedOnAdd();

        modelBuilder.Entity<TgSession>().Property(e => e.Id).ValueGeneratedOnAdd();
        //modelBuilder.Entity<TgSession>().HasOne<TgBot>().WithMany(b => b.Sessions).HasForeignKey(s => s.TgBotId);

        modelBuilder.Entity<TgBot>().Property(e => e.Id).ValueGeneratedOnAdd();
        modelBuilder.Entity<TgBot>().HasIndex(e => e.BotTokenHash).IsUnique();

        modelBuilder.Entity<TgBot>().HasMany(e => e.Settings).WithOne(e => e.TgBot)
            .HasForeignKey(e => e.TgBotId)
            .HasPrincipalKey(e => e.Id);
        modelBuilder.Entity<TgBot>().HasMany(e => e.Sessions).WithOne(e => e.TgBot)
            .HasForeignKey(e => e.TgBotId)
            .HasPrincipalKey(e => e.Id);

        modelBuilder.Entity<TgBotSettings>().Property(e => e.Id).ValueGeneratedOnAdd();
        //modelBuilder.Entity<TgBotSettings>().HasOne<TgBot>().WithMany(b => b.Settings).HasForeignKey(s => s.TgBotId);

        modelBuilder
            .HasDbFunction(() => StronglyTypedIdValue.InnerValue(default(TgSessionRecordId)))
            .HasTranslation(args => new SqlFunctionExpression(
                functionName: "",
                arguments: args,
                nullable: false,
                argumentsPropagateNullability: [false],
                type: typeof(long),
                typeMapping: null
            ))
            .HasParameter("value")
            .HasStoreType("integer");

        modelBuilder
            .HasDbFunction(() => StronglyTypedIdValue.InnerValue(default(UpdateOffset)))
            .HasTranslation(args => new SqlFunctionExpression(
                functionName: "",
                arguments: args,
                nullable: false,
                argumentsPropagateNullability: [false],
                type: typeof(long),
                typeMapping: null
            ))
            .HasParameter("value")
            .HasStoreType("integer")
            ;
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // configurationBuilder.Properties<UpdateOffset>().HaveConversion<UpdateOffsetConverter>();
        configurationBuilder.Properties<TgSessionId>().HaveConversion<TgSessionIdConverter>();
        configurationBuilder.Properties<TgBotId>().HaveConversion<TgBotIdConverter>();
        configurationBuilder.Properties<TgBotSettingsId>().HaveConversion<SettingsIdConverter>();
        configurationBuilder.Properties<TgSessionRecordId>().HaveConversion<TgSessionRecordIdConverter>();
        configurationBuilder.Properties<UpdateOffset>().HaveConversion<UpdateOffsetConverter>();
    }

    // private class UpdateOffsetConverter : ValueConverter<UpdateOffset, int>
    // {
    //     public UpdateOffsetConverter()
    //         : base(v => v.Offset, v => new(v))
    //     {
    //     }
    // }

    private class TgSessionIdConverter : ValueConverter<TgSessionId, long>
    {
        public TgSessionIdConverter()
            : base(v => v.Value, v => new(v))
        {
        }
    }

    private class SettingsIdConverter : ValueConverter<TgBotSettingsId, long>
    {
        public SettingsIdConverter()
            : base(v => v.Value, v => new(v))
        {
        }
    }

    private class TgBotIdConverter : ValueConverter<TgBotId, long>
    {
        public TgBotIdConverter()
            : base(v => v.Value, v => new(v))
        {
        }
    }

    private class TgSessionRecordIdConverter : ValueConverter<TgSessionRecordId, long>
    {
        public TgSessionRecordIdConverter()
            : base(v => v.Value, v => new(v))
        {
        }
    }

    private class UpdateOffsetConverter : ValueConverter<UpdateOffset, long>
    {
        public UpdateOffsetConverter()
            : base(v => v.Value, v => new(v))
        {
        }
    }
}
