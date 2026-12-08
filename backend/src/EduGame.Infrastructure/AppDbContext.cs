using System.Text.Json;
using EduGame.Domain.Content;
using EduGame.Domain.Players;
using EduGame.Domain.Sessions;
using EduGame.Infrastructure.Identity;
using EduGame.Infrastructure.Seeding;
using EduGame.Problems;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace EduGame.Infrastructure;

public class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>(options), IDataProtectionKeyContext
{
    public DbSet<Subject> Subjects => Set<Subject>();
    public DbSet<Level> Levels => Set<Level>();
    public DbSet<Skill> Skills => Set<Skill>();
    public DbSet<BnccSkill> BnccSkills => Set<BnccSkill>();
    public DbSet<ClassroomAssignment> ClassroomAssignments => Set<ClassroomAssignment>();
    public DbSet<PracticeGoal> PracticeGoals => Set<PracticeGoal>();
    public DbSet<Domain.Billing.Subscription> Subscriptions => Set<Domain.Billing.Subscription>();
    public DbSet<ProblemTemplate> ProblemTemplates => Set<ProblemTemplate>();
    public DbSet<CuratedProblem> CuratedProblems => Set<CuratedProblem>();
    public DbSet<Classroom> Classrooms => Set<Classroom>();
    public DbSet<ClassroomMember> ClassroomMembers => Set<ClassroomMember>();
    public DbSet<Region> Regions => Set<Region>();
    public DbSet<Stage> Stages => Set<Stage>();

    public DbSet<PlayerProfile> Profiles => Set<PlayerProfile>();
    public DbSet<SkillMastery> SkillMasteries => Set<SkillMastery>();
    public DbSet<SubjectProgress> SubjectProgresses => Set<SubjectProgress>();
    public DbSet<StageProgress> StageProgresses => Set<StageProgress>();
    public DbSet<DailyActivity> DailyActivities => Set<DailyActivity>();
    public DbSet<ProfileAchievement> ProfileAchievements => Set<ProfileAchievement>();

    public DbSet<GameSession> GameSessions => Set<GameSession>();
    public DbSet<SessionProblem> SessionProblems => Set<SessionProblem>();
    public DbSet<Attempt> Attempts => Set<Attempt>();
    public DbSet<Duel> Duels => Set<Duel>();

    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();
    public DbSet<Analytics.DailyVisit> DailyVisits => Set<Analytics.DailyVisit>();
    public DbSet<Analytics.CampaignVisit> CampaignVisits => Set<Analytics.CampaignVisit>();

    private static readonly JsonSerializerOptions Json = JsonSerializerOptions.Web;

    private static readonly ValueConverter<ProblemContent, string> ContentConverter = new(
        c => JsonSerializer.Serialize(c, Json),
        s => JsonSerializer.Deserialize<ProblemContent>(s, Json)!);

    private static readonly ValueComparer<ProblemContent> ContentComparer = new(
        (a, c) => JsonSerializer.Serialize(a, Json) == JsonSerializer.Serialize(c, Json),
        c => JsonSerializer.Serialize(c, Json).GetHashCode(),
        c => c);

    private static readonly ValueConverter<List<DuelProblem>, string> DuelProblemsConverter = new(
        c => JsonSerializer.Serialize(c, Json),
        s => JsonSerializer.Deserialize<List<DuelProblem>>(s, Json)!);

    private static readonly ValueComparer<List<DuelProblem>> DuelProblemsComparer = new(
        (a, c) => a!.SequenceEqual(c!),
        c => c.Aggregate(0, (h, p) => HashCode.Combine(h, p.GetHashCode())),
        c => c.ToList());

    /// <summary>Lê nomes e descrições do catálogo no idioma da requisição (o banco guarda o português).</summary>
    private static readonly ValueConverter<string, string> Translated = new(v => v, v => CatalogText.Translate(v));

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        // Tabelas do Identity em snake_case, como o resto do banco.
        b.Entity<AppUser>(e =>
        {
            e.ToTable("users");
            e.Property(x => x.SignupSource).HasMaxLength(64);
            e.Property(x => x.SignupMedium).HasMaxLength(64);
            e.Property(x => x.SignupCampaign).HasMaxLength(64);
            e.Property(x => x.SignupReferrer).HasMaxLength(64);
            e.HasIndex(x => x.SignupSource);
            e.Property(x => x.StripeCustomerId).HasMaxLength(64);
            e.HasIndex(x => x.StripeCustomerId);
        });
        b.Entity<IdentityRole<Guid>>().ToTable("roles");
        b.Entity<IdentityUserRole<Guid>>().ToTable("user_roles");
        b.Entity<IdentityUserClaim<Guid>>().ToTable("user_claims");
        b.Entity<IdentityUserLogin<Guid>>().ToTable("user_logins");
        b.Entity<IdentityUserToken<Guid>>().ToTable("user_tokens");
        b.Entity<IdentityRoleClaim<Guid>>().ToTable("role_claims");

        // ---------- Conteúdo ----------
        b.Entity<Subject>(e =>
        {
            e.HasIndex(x => x.Slug).IsUnique();
            e.Property(x => x.Slug).HasMaxLength(64);
            e.Property(x => x.Name).HasMaxLength(128).HasConversion(Translated);
            e.Property(x => x.Icon).HasMaxLength(16);
        });

        b.Entity<Level>(e =>
        {
            e.HasIndex(x => new { x.SubjectId, x.Slug }).IsUnique();
            e.Property(x => x.Slug).HasMaxLength(64);
            e.Property(x => x.Name).HasMaxLength(128).HasConversion(Translated);
            e.Property(x => x.Icon).HasMaxLength(16);
            e.HasOne(x => x.Subject).WithMany(s => s.Levels).HasForeignKey(x => x.SubjectId);
        });

        b.Entity<Skill>(e =>
        {
            e.HasIndex(x => new { x.SubjectId, x.Slug }).IsUnique();
            e.Property(x => x.Slug).HasMaxLength(64);
            e.Property(x => x.Name).HasMaxLength(128).HasConversion(Translated);
            e.Property(x => x.Description).HasMaxLength(512).HasConversion(Translated);
            e.Property(x => x.BnccCodes).HasDefaultValueSql("'{}'::text[]");
            e.HasOne(x => x.Subject).WithMany().HasForeignKey(x => x.SubjectId);
            e.HasOne(x => x.Level).WithMany().HasForeignKey(x => x.LevelId);
        });

        b.Entity<BnccSkill>(e =>
        {
            e.HasKey(x => x.Code);
            e.Property(x => x.Code).HasMaxLength(16);
            e.Property(x => x.Component).HasMaxLength(32).HasConversion(Translated);
            e.Property(x => x.Grade).HasMaxLength(32).HasConversion(Translated);
            e.Property(x => x.Summary).HasMaxLength(512).HasConversion(Translated);
        });

        b.Entity<ProblemTemplate>(e =>
        {
            e.HasIndex(x => new { x.SkillId, x.GeneratorKey }).IsUnique();
            e.Property(x => x.GeneratorKey).HasMaxLength(64);
            e.HasOne(x => x.Skill).WithMany(s => s.Templates).HasForeignKey(x => x.SkillId);
        });

        b.Entity<CuratedProblem>(e =>
        {
            e.HasIndex(x => x.Slug).IsUnique();
            e.Property(x => x.Slug).HasMaxLength(96);
            e.HasOne<Skill>().WithMany().HasForeignKey(x => x.SkillId);
            e.Property(x => x.Content).HasColumnType("jsonb").HasConversion(ContentConverter, ContentComparer);
        });

        b.Entity<Region>(e =>
        {
            e.HasIndex(x => new { x.SubjectId, x.Slug }).IsUnique();
            e.Property(x => x.Slug).HasMaxLength(64);
            e.Property(x => x.Name).HasMaxLength(128).HasConversion(Translated);
            e.Property(x => x.Description).HasMaxLength(512).HasConversion(Translated);
            e.Property(x => x.Icon).HasMaxLength(16);
            e.HasOne(x => x.Subject).WithMany().HasForeignKey(x => x.SubjectId);
            e.HasOne(x => x.Level).WithMany().HasForeignKey(x => x.LevelId);
        });

        b.Entity<Stage>(e =>
        {
            e.HasIndex(x => new { x.RegionId, x.Slug }).IsUnique();
            e.Property(x => x.Slug).HasMaxLength(64);
            e.Property(x => x.Name).HasMaxLength(128).HasConversion(Translated);
            e.HasOne(x => x.Region).WithMany(r => r.Stages).HasForeignKey(x => x.RegionId);
        });

        // ---------- Jogadores ----------
        b.Entity<PlayerProfile>(e =>
        {
            e.ToTable("player_profiles");
            e.HasIndex(x => x.UserId);
            e.Property(x => x.Nickname).HasMaxLength(20);
            e.Property(x => x.Avatar).HasMaxLength(16);
            e.Property(x => x.Accessory).HasMaxLength(32).HasDefaultValue("nenhum");
            e.Property(x => x.Color).HasMaxLength(32).HasDefaultValue("padrao");
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<SkillMastery>(e =>
        {
            e.ToTable("skill_mastery");
            e.HasKey(x => new { x.ProfileId, x.SkillId });
            e.HasOne<PlayerProfile>().WithMany().HasForeignKey(x => x.ProfileId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Skill>().WithMany().HasForeignKey(x => x.SkillId);
        });

        b.Entity<SubjectProgress>(e =>
        {
            e.ToTable("subject_progress");
            e.HasKey(x => new { x.ProfileId, x.SubjectId });
            e.HasOne<PlayerProfile>().WithMany().HasForeignKey(x => x.ProfileId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Subject>().WithMany().HasForeignKey(x => x.SubjectId);
            e.HasOne<Level>().WithMany().HasForeignKey(x => x.CurrentLevelId);
        });

        b.Entity<StageProgress>(e =>
        {
            e.ToTable("stage_progress");
            e.HasKey(x => new { x.ProfileId, x.StageId });
            e.HasOne<PlayerProfile>().WithMany().HasForeignKey(x => x.ProfileId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Stage>().WithMany().HasForeignKey(x => x.StageId);
        });

        b.Entity<DailyActivity>(e =>
        {
            e.ToTable("daily_activity");
            e.HasKey(x => new { x.ProfileId, x.Date });
            e.HasOne<PlayerProfile>().WithMany().HasForeignKey(x => x.ProfileId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<ProfileAchievement>(e =>
        {
            e.ToTable("profile_achievements");
            e.HasKey(x => new { x.ProfileId, x.Slug });
            e.Property(x => x.Slug).HasMaxLength(64);
            e.HasOne<PlayerProfile>().WithMany().HasForeignKey(x => x.ProfileId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Classroom>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique();
            e.HasIndex(x => x.OwnerUserId);
            e.Property(x => x.Name).HasMaxLength(60);
            e.Property(x => x.Code).HasMaxLength(16);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.OwnerUserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<ClassroomMember>(e =>
        {
            e.HasKey(x => new { x.ClassroomId, x.ProfileId });
            e.HasOne<Classroom>().WithMany().HasForeignKey(x => x.ClassroomId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<PlayerProfile>().WithMany().HasForeignKey(x => x.ProfileId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<ClassroomAssignment>(e =>
        {
            e.ToTable("classroom_assignments");
            e.HasIndex(x => new { x.ClassroomId, x.CreatedAt });
            e.HasIndex(x => x.StageId);
            e.Property(x => x.Note).HasMaxLength(140);
            e.HasOne<Classroom>().WithMany().HasForeignKey(x => x.ClassroomId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Stage>().WithMany().HasForeignKey(x => x.StageId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Domain.Billing.Subscription>(e =>
        {
            e.ToTable("subscriptions");
            e.HasIndex(x => x.UserId);
            e.Property(x => x.Plan).HasMaxLength(32);
            e.Property(x => x.Note).HasMaxLength(200);
            e.Property(x => x.Source).HasMaxLength(16).HasDefaultValue("manual");
            e.Property(x => x.ExternalId).HasMaxLength(128);
            e.Property(x => x.ExternalStatus).HasMaxLength(32);
            e.HasIndex(x => x.ExternalId).IsUnique().HasFilter("external_id IS NOT NULL");
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<PracticeGoal>(e =>
        {
            e.ToTable("practice_goals");
            e.HasIndex(x => new { x.ProfileId, x.CompletedAt });
            e.HasOne<PlayerProfile>().WithMany().HasForeignKey(x => x.ProfileId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Skill>().WithMany().HasForeignKey(x => x.SkillId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Analytics.DailyVisit>(e =>
        {
            e.ToTable("daily_visits");
            e.HasKey(x => new { x.UserId, x.Date });
            e.HasIndex(x => x.Date);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Analytics.CampaignVisit>(e =>
        {
            e.ToTable("campaign_visits");
            e.HasKey(x => new { x.Date, x.Source, x.Medium, x.Campaign });
            e.Property(x => x.Source).HasMaxLength(64);
            e.Property(x => x.Medium).HasMaxLength(64);
            e.Property(x => x.Campaign).HasMaxLength(64);
        });

        // ---------- Sessões ----------
        b.Entity<GameSession>(e =>
        {
            e.HasIndex(x => new { x.ProfileId, x.StartedAt });
            // Um desafio diário por tópico por dia.
            e.HasIndex(x => new { x.ProfileId, x.SubjectId, x.DailyDate }).IsUnique().HasFilter("daily_date IS NOT NULL");
            e.Property(x => x.Mode).HasMaxLength(32);
            e.Ignore(x => x.IsFinished);
            e.HasOne<PlayerProfile>().WithMany().HasForeignKey(x => x.ProfileId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Subject>().WithMany().HasForeignKey(x => x.SubjectId);
            e.HasOne<Stage>().WithMany().HasForeignKey(x => x.StageId);
            e.HasOne<Level>().WithMany().HasForeignKey(x => x.LevelId);
            e.HasOne<Level>().WithMany().HasForeignKey(x => x.ResultLevelId);
            // Se o desafio sumir (quem criou apagou o perfil), as partidas ficam no histórico de cada um.
            e.HasOne<Duel>().WithMany().HasForeignKey(x => x.DuelId).OnDelete(DeleteBehavior.SetNull);
            // Cada perfil joga um desafio uma vez só.
            e.HasIndex(x => new { x.DuelId, x.ProfileId }).IsUnique().HasFilter("duel_id IS NOT NULL");
            e.HasMany(x => x.Problems).WithOne().HasForeignKey(p => p.SessionId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<SessionProblem>(e =>
        {
            e.HasIndex(x => new { x.SessionId, x.Order }).IsUnique();
            e.Property(x => x.GeneratorKey).HasMaxLength(64);
            e.HasOne<Skill>().WithMany().HasForeignKey(x => x.SkillId);
            e.Property(x => x.Content).HasColumnType("jsonb").HasConversion(ContentConverter, ContentComparer);
            e.HasOne(x => x.Attempt).WithOne().HasForeignKey<Attempt>(a => a.SessionProblemId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Duel>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique();
            e.HasIndex(x => x.CreatorProfileId);
            e.Property(x => x.Code).HasMaxLength(16);
            e.Property(x => x.Problems).HasColumnType("jsonb").HasConversion(DuelProblemsConverter, DuelProblemsComparer);
            e.HasOne<PlayerProfile>().WithMany().HasForeignKey(x => x.CreatorProfileId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Subject>().WithMany().HasForeignKey(x => x.SubjectId);
            e.HasOne<Skill>().WithMany().HasForeignKey(x => x.SkillId);
        });

        b.Entity<Attempt>(e =>
        {
            e.HasIndex(x => x.SessionProblemId).IsUnique();
            e.HasIndex(x => x.CreatedAt);
            e.Property(x => x.Answer).HasMaxLength(256);
        });
    }
}
