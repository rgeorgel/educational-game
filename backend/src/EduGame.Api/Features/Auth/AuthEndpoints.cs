using System.ComponentModel.DataAnnotations;
using System.Text;
using EduGame.Api.Common;
using EduGame.Api.Features.Email;
using EduGame.Api.Features.Profiles;
using EduGame.Domain.Players;
using EduGame.Infrastructure;
using EduGame.Infrastructure.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using static EduGame.Problems.Lang;

namespace EduGame.Api.Features.Auth;

public static class AuthEndpoints
{
    /// <summary>Por quanto tempo o aparelho "lembra" do convidado (renovado a cada acesso).</summary>
    public static readonly TimeSpan GuestCookieLifetime = TimeSpan.FromDays(365);

    /// <summary>
    /// Cadastro da conta de quem joga. Com apelido e avatar, já cria o perfil do dono da conta
    /// (como no modo convidado); sem eles, a conta nasce sem perfis (compatível com clientes antigos).
    /// </summary>
    public sealed record RegisterRequest(string Email, string Password, bool AcceptTerms, OriginRequest? Origin = null, string? Nickname = null, string? Avatar = null);
    public sealed record LoginRequest(string Email, string Password);
    public sealed record GuestRequest(string Nickname, string Avatar, OriginRequest? Origin = null);
    public sealed record ForgotPasswordRequest(string Email);
    public sealed record ResetPasswordRequest(string UserId, string Token, string Password);

    /// <summary>Intervalo mínimo entre dois e-mails de nova senha para a mesma conta (evita encher a caixa de alguém).</summary>
    public static readonly TimeSpan ResetEmailInterval = TimeSpan.FromMinutes(2);

    public sealed record MeResponse(string? Email, bool IsGuest, IReadOnlyList<ProfileEndpoints.ProfileDto> Profiles);

    public static void MapAuth(this RouteGroupBuilder api)
    {
        var auth = api.MapGroup("/auth").WithTags("Auth").RequireRateLimiting(RateLimits.Auth);

        auth.MapPost("/register", async (RegisterRequest req, HttpContext http, UserManager<AppUser> users, SignInManager<AppUser> signIn, AppDbContext db, GameClock clock, CancellationToken ct) =>
        {
            if (ValidateAccountData(req.Email, req.AcceptTerms, out var email) is { } invalid) return invalid;
            var nickname = req.Nickname?.Trim();
            var withProfile = !string.IsNullOrEmpty(nickname) || req.Avatar is not null;
            if (withProfile && ProfileEndpoints.ValidateNicknameAndAvatar(nickname ?? "", req.Avatar ?? "") is { } invalidProfile) return invalidProfile;

            var user = new AppUser { UserName = email, Email = email, ConsentAcceptedAt = DateTimeOffset.UtcNow, LastSeenAt = DateTimeOffset.UtcNow };
            SignupOrigin.Apply(user, req.Origin, http.Request.Host.Host);
            var result = await users.CreateAsync(user, req.Password ?? "");
            if (!result.Succeeded) return IdentityError(result);

            List<ProfileEndpoints.ProfileDto> profiles = [];
            if (withProfile)
            {
                var profile = new PlayerProfile { UserId = user.Id, Nickname = nickname!, Avatar = req.Avatar! };
                db.Profiles.Add(profile);
                await db.SaveChangesAsync(ct);
                profiles.Add(ProfileEndpoints.ToDto(profile));
            }

            await signIn.SignInAsync(user, isPersistent: true);
            await db.RecordVisitAsync(user.Id, clock.Today, ct);
            SendWelcome(http, email);
            return Results.Ok(new MeResponse(email, false, profiles));
        });

        // Jogar sem cadastro: cria uma conta de convidado (só apelido) presa a este aparelho.
        api.MapPost("/auth/guest", async (GuestRequest req, HttpContext http, UserManager<AppUser> users, SignInManager<AppUser> signIn, AppDbContext db, GameClock clock, CancellationToken ct) =>
        {
            var nickname = (req.Nickname ?? "").Trim();
            if (ProfileEndpoints.ValidateNicknameAndAvatar(nickname, req.Avatar) is { } invalid) return invalid;

            var user = new AppUser { UserName = $"convidado-{Guid.NewGuid():N}", IsGuest = true, LastSeenAt = DateTimeOffset.UtcNow };
            SignupOrigin.Apply(user, req.Origin, http.Request.Host.Host);
            var result = await users.CreateAsync(user);
            if (!result.Succeeded) return IdentityError(result);

            var profile = new PlayerProfile { UserId = user.Id, Nickname = nickname, Avatar = req.Avatar };
            db.Profiles.Add(profile);
            await db.SaveChangesAsync(ct);
            await db.RecordVisitAsync(user.Id, clock.Today, ct);

            // Cookie longo: quem volta neste aparelho continua de onde parou.
            await signIn.SignInAsync(user, new AuthenticationProperties
            {
                IsPersistent = true,
                ExpiresUtc = DateTimeOffset.UtcNow.Add(GuestCookieLifetime),
            });
            return Results.Ok(new MeResponse(null, true, [ProfileEndpoints.ToDto(profile)]));
        }).RequireRateLimiting(RateLimits.Guest).WithTags("Auth");

        auth.MapPost("/login", async (LoginRequest req, UserManager<AppUser> users, SignInManager<AppUser> signIn, AppDbContext db, GameClock clock, CancellationToken ct) =>
        {
            var user = await users.FindByEmailAsync(req.Email?.Trim() ?? "");
            if (user is null)
                return Results.Problem(title: Tr("Login inválido", "Invalid login", "Inicio de sesión no válido"), detail: Tr("E-mail ou senha incorretos.", "Wrong email or password.", "Correo o contraseña incorrectos."), statusCode: StatusCodes.Status401Unauthorized);

            var result = await signIn.PasswordSignInAsync(user, req.Password ?? "", isPersistent: true, lockoutOnFailure: true);
            if (result.IsLockedOut)
                return Results.Problem(title: Tr("Conta bloqueada", "Account locked", "Cuenta bloqueada"), detail: Tr("Muitas tentativas. Tente de novo em alguns minutos.", "Too many attempts. Try again in a few minutes.", "Demasiados intentos. Vuelve a intentarlo en unos minutos."), statusCode: StatusCodes.Status429TooManyRequests);
            if (!result.Succeeded)
                return Results.Problem(title: Tr("Login inválido", "Invalid login", "Inicio de sesión no válido"), detail: Tr("E-mail ou senha incorretos.", "Wrong email or password.", "Correo o contraseña incorrectos."), statusCode: StatusCodes.Status401Unauthorized);

            user.LastSeenAt = DateTimeOffset.UtcNow;
            await users.UpdateAsync(user);
            await db.RecordVisitAsync(user.Id, clock.Today, ct);
            var profiles = await ProfileEndpoints.ListAsync(db, user.Id, ct);
            return Results.Ok(new MeResponse(user.Email!, false, profiles));
        });

        // Esqueci a senha: sempre responde igual (não revela se o e-mail tem conta) e manda o link por e-mail.
        auth.MapPost("/forgot-password", async (ForgotPasswordRequest req, HttpContext http, UserManager<AppUser> users,
            EmailQueue emails, EmailSettings emailSettings, PublicUrl publicUrl, IMemoryCache cache, IHostEnvironment env, ILoggerFactory logs) =>
        {
            var email = req.Email?.Trim() ?? "";
            if (!new EmailAddressAttribute().IsValid(email) || email.Length > 254)
                return ApiResults.Validation("email", Tr("Informe um e-mail válido.", "Enter a valid email address.", "Escribe un correo válido."));

            var baseUrl = publicUrl.For(http.Request);
            if (baseUrl is null || (!emailSettings.Enabled && env.IsProduction()))
            {
                logs.CreateLogger("Auth").LogError("Recuperação de senha indisponível: configure PUBLIC_BASE_URL, SMTP_HOST e EMAIL_FROM.");
                return Results.Problem(title: "Indisponível", statusCode: StatusCodes.Status503ServiceUnavailable,
                    detail: Tr("A recuperação de senha está indisponível no momento. Tente mais tarde ou fale com o suporte.", "Password recovery is unavailable right now. Try again later or contact support.", "La recuperación de contraseña no está disponible en este momento. Inténtalo más tarde o contacta con soporte."));
            }

            var user = await users.FindByEmailAsync(email);
            if (user is { IsGuest: false, Email: not null } && cache.TryGetValue($"reset:{user.Id}", out _) is false)
            {
                cache.Set($"reset:{user.Id}", true, ResetEmailInterval);
                var token = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(await users.GeneratePasswordResetTokenAsync(user)));
                emails.Enqueue(EmailTemplates.PasswordReset(user.Email, $"{baseUrl}/jogar#/nova-senha/{user.Id:N}/{token}"));
            }
            return Results.Accepted(value: new { message = Tr("Se houver uma conta com este e-mail, enviamos um link para criar uma senha nova.", "If there is an account with this email, we sent a link to create a new password.", "Si hay una cuenta con este correo, te enviamos un enlace para crear una contraseña nueva.") });
        });

        // Link do e-mail: troca a senha, destrava a conta e já entra.
        auth.MapPost("/reset-password", async (ResetPasswordRequest req, HttpContext http, UserManager<AppUser> users, SignInManager<AppUser> signIn,
            AppDbContext db, GameClock clock, EmailQueue emails, PublicUrl publicUrl, CancellationToken ct) =>
        {
            var invalidLink = ApiResults.Validation("token", Tr("Este link não vale mais. Peça um novo em \"Esqueci minha senha\".", "This link is no longer valid. Request a new one under \"Forgot my password\".", "Este enlace ya no es válido. Pide uno nuevo en \"Olvidé mi contraseña\"."));
            if (!Guid.TryParse(req.UserId, out var userId)) return invalidLink;
            var user = await users.FindByIdAsync(userId.ToString());
            if (user is null || user.IsGuest || user.Email is null) return invalidLink;

            string token;
            try { token = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(req.Token ?? "")); }
            catch (FormatException) { return invalidLink; }

            var password = req.Password ?? "";
            foreach (var validator in users.PasswordValidators)
                if (!(await validator.ValidateAsync(users, user, password)).Succeeded)
                    return ApiResults.Validation("password", Tr("A senha precisa ter pelo menos 8 caracteres.", "The password must have at least 8 characters.", "La contraseña debe tener al menos 8 caracteres."));

            var result = await users.ResetPasswordAsync(user, token, password);
            if (!result.Succeeded) return result.Errors.Any(e => e.Code == "InvalidToken") ? invalidLink : IdentityError(result);

            // Quem abriu o link provou que o e-mail é seu.
            user.EmailConfirmed = true;
            user.LastSeenAt = DateTimeOffset.UtcNow;
            await users.UpdateAsync(user);
            await users.ResetAccessFailedCountAsync(user);
            await users.SetLockoutEndDateAsync(user, null);

            await signIn.SignInAsync(user, isPersistent: true);
            await db.RecordVisitAsync(user.Id, clock.Today, ct);
            if (publicUrl.For(http.Request) is { } baseUrl) emails.Enqueue(EmailTemplates.PasswordChanged(user.Email, baseUrl));
            return Results.Ok(new MeResponse(user.Email, false, await ProfileEndpoints.ListAsync(db, user.Id, ct)));
        });

        auth.MapPost("/logout", async (SignInManager<AppUser> signIn) =>
        {
            await signIn.SignOutAsync();
            return Results.NoContent();
        });

        // "Salvar progresso": transforma o convidado em conta normal, mantendo tudo (mesmo id, perfis e progresso).
        api.MapPost("/auth/upgrade", async (RegisterRequest req, HttpContext http, UserManager<AppUser> users, SignInManager<AppUser> signIn, AppDbContext db, CancellationToken ct) =>
        {
            var user = await users.GetUserAsync(http.User);
            if (user is null) return Results.Unauthorized();
            if (!user.IsGuest) return ApiResults.Conflict(Tr("Esta conta já está salva.", "This account is already saved.", "Esta cuenta ya está guardada."));
            if (ValidateAccountData(req.Email, req.AcceptTerms, out var email) is { } invalid) return invalid;
            if (await users.FindByEmailAsync(email) is not null)
                return ApiResults.Validation("email", Tr("Já existe uma conta com este e-mail. Use outro e-mail ou entre nessa conta (o progresso deste aparelho não é juntado).", "There is already an account with this email. Use another email or sign in to that account (progress on this device won't be merged).", "Ya existe una cuenta con este correo. Usa otro correo o entra en esa cuenta (el progreso de este dispositivo no se une)."));

            var password = req.Password ?? "";
            foreach (var validator in users.PasswordValidators)
                if (!(await validator.ValidateAsync(users, user, password)).Succeeded)
                    return ApiResults.Validation("password", Tr("A senha precisa ter pelo menos 8 caracteres.", "The password must have at least 8 characters.", "La contraseña debe tener al menos 8 caracteres."));

            user.IsGuest = false;
            user.Email = email;
            user.UserName = email;
            user.ConsentAcceptedAt = DateTimeOffset.UtcNow;
            var result = await users.AddPasswordAsync(user, password); // também salva e-mail/nome normalizados
            if (!result.Succeeded)
            {
                user.IsGuest = true;
                return IdentityError(result);
            }

            // A troca de senha muda o carimbo de segurança: renova o login (cookie normal de conta).
            await signIn.SignInAsync(user, isPersistent: true);
            SendWelcome(http, email);
            var profiles = await ProfileEndpoints.ListAsync(db, user.Id, ct);
            return Results.Ok(new MeResponse(email, false, profiles));
        }).RequireAuthorization().RequireRateLimiting(RateLimits.Auth).WithTags("Auth");

        api.MapGet("/me", async (HttpContext http, UserManager<AppUser> users, AppDbContext db, GameClock clock, CancellationToken ct) =>
        {
            var user = await users.GetUserAsync(http.User);
            if (user is null) return Results.Unauthorized();

            // Registra o último acesso (no máximo de hora em hora, para não escrever a cada chamada).
            if (user.LastSeenAt is null || DateTimeOffset.UtcNow - user.LastSeenAt > TimeSpan.FromHours(1))
            {
                user.LastSeenAt = DateTimeOffset.UtcNow;
                await users.UpdateAsync(user);
            }

            // O app chama /me uma vez ao abrir: conta como um acesso do dia.
            await db.RecordVisitAsync(user.Id, clock.Today, ct);

            var profiles = await ProfileEndpoints.ListAsync(db, user.Id, ct);
            return Results.Ok(new MeResponse(user.Email, user.IsGuest, profiles));
        }).RequireAuthorization().WithTags("Auth");

        // LGPD: o dono da conta pode apagar a conta e todos os dados dos perfis (convidados também).
        api.MapDelete("/me", async (HttpContext http, UserManager<AppUser> users, SignInManager<AppUser> signIn, AppDbContext db, CancellationToken ct) =>
        {
            var user = await users.GetUserAsync(http.User);
            if (user is null) return Results.Unauthorized();
            await db.Profiles.Where(p => p.UserId == user.Id).ExecuteDeleteAsync(ct);
            await users.DeleteAsync(user);
            await signIn.SignOutAsync();
            return Results.NoContent();
        }).RequireAuthorization().WithTags("Auth");
    }

    private static void SendWelcome(HttpContext http, string email)
    {
        if (http.RequestServices.GetRequiredService<PublicUrl>().For(http.Request) is { } baseUrl)
            http.RequestServices.GetRequiredService<EmailQueue>().Enqueue(EmailTemplates.Welcome(email, baseUrl));
    }

    private static IResult? ValidateAccountData(string? rawEmail, bool acceptTerms, out string email)
    {
        email = rawEmail?.Trim() ?? "";
        if (!acceptTerms)
            return ApiResults.Validation("acceptTerms", Tr("Para criar a conta, confirme que tem 18 anos ou mais e aceite os termos.", "To create the account, confirm that you are 18 or older and accept the terms.", "Para crear la cuenta, confirma que tienes 18 años o más y acepta los términos."));
        if (!new EmailAddressAttribute().IsValid(email) || email.Length > 254)
            return ApiResults.Validation("email", Tr("Informe um e-mail válido.", "Enter a valid email address.", "Escribe un correo válido."));
        return null;
    }

    private static IResult IdentityError(IdentityResult result)
    {
        var duplicate = result.Errors.Any(e => e.Code is "DuplicateEmail" or "DuplicateUserName");
        return duplicate
            ? ApiResults.Validation("email", Tr("Já existe uma conta com este e-mail.", "There is already an account with this email.", "Ya existe una cuenta con este correo."))
            : ApiResults.Validation("password", Tr("A senha precisa ter pelo menos 8 caracteres.", "The password must have at least 8 characters.", "La contraseña debe tener al menos 8 caracteres."));
    }
}

public static class GuestAccess
{
    /// <summary>Convidados não podem usar recursos que envolvem outras pessoas (turmas).</summary>
    public static Task<bool> IsGuestAsync(this AppDbContext db, Guid userId, CancellationToken ct) =>
        db.Users.Where(u => u.Id == userId).Select(u => u.IsGuest).SingleOrDefaultAsync(ct);
}
