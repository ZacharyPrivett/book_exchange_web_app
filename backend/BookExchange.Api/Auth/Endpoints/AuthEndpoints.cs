using System.Security.Claims;
using BookExchange.Api.Auth.Dtos;
using BookExchange.Api.Auth.Entities;
using BookExchange.Api.Auth.Services;
using BookExchange.Api.Legal;
using BookExchange.Api.Legal.Entities;
using BookExchange.Api.Users;
using BookExchange.Api.Users.Entities;
using BookExchange.Api.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Authentication;

namespace BookExchange.Api.Auth.Endpoints;

public static class AuthEndpoints
{
    public static RouteGroupBuilder MapAuthEndpoints(this WebApplication app)
    {
        var authGroup = app.MapGroup("auth").WithTags("Authentication");

        // Registration
        authGroup.MapPost("register", Register)
            .WithName("Register")
            .Produces<AuthResponseDto>(StatusCodes.Status201Created)
            .Produces<ValidationProblemDetails>(StatusCodes.Status400BadRequest);

        // Login
        authGroup.MapPost("login", Login)
            .WithName("Login")
            .Produces<AuthResponseDto>(StatusCodes.Status200OK)
            .Produces<ProblemDetails>(StatusCodes.Status401Unauthorized);

        // Refresh
        authGroup.MapPost("refresh", RefreshToken)
            .WithName("RefreshToken")
            .Produces<AuthResponseDto>(StatusCodes.Status200OK)
            .Produces<ProblemDetails>(StatusCodes.Status400BadRequest);

        // Confirm Email
        authGroup.MapGet("confirm-email", ConfirmEmail)
            .WithName("ConfirmEmail")
            .Produces(StatusCodes.Status200OK)
            .Produces<ProblemDetails>(StatusCodes.Status400BadRequest);

        // Forgot Password
        authGroup.MapPost("forgot-password", ForgotPassword)
            .WithName("ForgotPassword")
            .Produces(StatusCodes.Status200OK);

        // Reset Password
        authGroup.MapPost("reset-password", ResetPassword)
            .WithName("ResetPassword")
            .Produces(StatusCodes.Status200OK)
            .Produces<ProblemDetails>(StatusCodes.Status400BadRequest); 

        // OAuth Login (Google/Microsoft)
        authGroup.MapGet("external-login/{provider}", ExternalLogin)
            .WithName("ExternalLogin")
            .Produces(StatusCodes.Status302Found);

        // OAuth Callback (Google/Microsoft)
        authGroup.MapGet("external-login-callback", ExternalLoginCallback)
            .WithName("ExternalLoginCallback")
            .Produces<AuthResponseDto>(StatusCodes.Status200OK);

        // Create admin group - auth/admin
        var adminGroup = authGroup.MapGroup("admin")
            .RequireAuthorization("Admin")
            .WithTags("Admin");
        
        adminGroup.MapPost("assign-role", AssignRole)
            .WithName("AssignRole");
        
        adminGroup.MapPost("remove-role", RemoveRole)
            .WithName("RemoveRole");

        return authGroup;
    }

    // Register
    private static async Task<IResult> Register(
        RegisterDto dto,
        UserManager<ApplicationUser> userManager,
        IJwtService jwtService,
        IEmailService emailService,  
        IConfiguration configuration,
        BookExchangeContext context,
        ILegalAcceptanceService legalService)
    {
        var ageError = UserProfileValidator.ValidateAdultAge(dto.Age);
        if (ageError != null)
        {
            return Results.BadRequest(new { message = ageError });
        }

        var legalError = LegalVersions.ValidateAcceptance(dto.TermsVersion, dto.PrivacyVersion);
        if (legalError != null)
        {
            return Results.BadRequest(new { message = legalError });
        }

        // Check if user already exist
        var existingUser = await userManager.FindByEmailAsync(dto.Email);

        if (existingUser != null)
        {
            return Results.BadRequest(new { message = "User with this email already exists"});
        }

        // Check if DisplayName is available
        var existingDisplayName = await context.UserProfiles.AnyAsync(p => p.DisplayName == dto.DisplayName);

        if (existingDisplayName)
        {
            return Results.BadRequest(new { message = "Username is taken"});   
        }

        // Create ApplicationUser for auth
        var user = new ApplicationUser
        {
            UserName = dto.Email,
            Email = dto.Email,
            CreatedAt = DateTime.UtcNow 
        };

        var results = await userManager.CreateAsync(user, dto.Password);

        if (!results.Succeeded)
        {
            return Results.BadRequest(new { errors = results.Errors.Select(e => e.Description) });
        }

        // Create UserProfile
        var profile = new UserProfile
        {
            UserId = user.Id,
            FirstName = dto.FirstName,
            LastName = dto.LastName,
            DisplayName = dto.DisplayName,
            PhoneNumber = dto.PhoneNumber,
            Age = dto.Age,
            CreatedAt = DateTime.UtcNow
        };

        context.UserProfiles.Add(profile);
        await context.SaveChangesAsync();

        await legalService.RecordAcceptanceAsync(user.Id, dto.TermsVersion!, dto.PrivacyVersion!, AcceptanceSource.Signup);

        // Assign default "User" role
        await userManager.AddToRoleAsync(user, "User");

        // Generate email confirmation token
        var emailToken = await userManager.GenerateEmailConfirmationTokenAsync(user);
        var frontendUrl = configuration["AppUrls:FrontendUrl"];
        var confirmationLink = $"{frontendUrl}/auth/confirm-email?userId={user.Id}$token={Uri.EscapeDataString(emailToken)}";

        // Send confirmation email 
        await emailService.SendEmailConfirmationAsync(user.Email!, confirmationLink);

        // Generate tokens
        var roles = await userManager.GetRolesAsync(user);
        var accessToken = jwtService.GenerateAccessToken(user, roles);
        var refreshToken = await jwtService.CreateRefreshTokenAsync(user.Id);

        var response = new AuthResponseDto(
            accessToken,
            refreshToken.Token,
            user.Id,
            user.Email!,
            profile.DisplayName,
            roles.ToList()
        );

        return Results.Created($"/auth/user/{user.Id}", response);
    }

    // Login
    private static async Task<IResult> Login(
        LoginDto dto,
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        IJwtService jwtService,
        BookExchangeContext context)
    {
        var user = await userManager.FindByEmailAsync(dto.Email);
        if (user == null)
        {
            return Results.Unauthorized();
        }

        // Soft-deleted accounts must not sign in.
        if (!user.IsActive)
        {
            return Results.Unauthorized();
        }

        // ToDo: add back in durring porduction

        // Check if email is confirmed
        // if (!await userManager.IsEmailConfirmedAsync(user))
        // {
        //     return Results.BadRequest(new { message = "Email not confirmed. Please check you inbox." });
        // }

        var result = await signInManager.CheckPasswordSignInAsync(user, dto.Password, lockoutOnFailure: true);

        if (!result.Succeeded)
        {
            if (result.IsLockedOut)
            {
                return Results.BadRequest(new { message = "Account locked due to multipe failed login attempts." });
            }
            return Results.Unauthorized();
        }

        // Load user profile
        var profile = await context.UserProfiles.FirstOrDefaultAsync(p => p.UserId == user.Id);

        if (profile == null)
        {
            return Results.Problem("User profile not found");
        }

        // Generate tokens
        var roles = await userManager.GetRolesAsync(user);
        var accessToken = jwtService.GenerateAccessToken(user, roles);
        var refreshToken = await jwtService.CreateRefreshTokenAsync(user.Id);

        var response = new AuthResponseDto(
            accessToken,
            refreshToken.Token,
            user.Id,
            user.Email!,
            profile.DisplayName,
            roles.ToList()
        );

        return Results.Ok(response);
    }   
    
    private static async Task<IResult> RefreshToken(
        RefreshTokenDto dto,
        UserManager<ApplicationUser> userManager,
        IJwtService jwtService,
        BookExchangeContext context)
    {
        // Validate the expired access token
        var principal = jwtService.GetPrincipalFromExpiredToken(dto.AccessToken);
        if (principal == null)
        {
            //Console.WriteLine("Invalid access token");
            return Results.BadRequest(new {message = "Invalid access token" });
        }

        var userId = principal.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
        if (userId == null)
        {
            return Results.BadRequest(new { message = "Invalid token claims" });
        }

        // Validate refresh token
        var refreshToken = await jwtService.GetValidRefreshTokenAsync(dto.RefreshToken);
        if (refreshToken == null || refreshToken.UserId != userId)
        {
            return Results.BadRequest(new { message = "Invalid or expired refresh token" });
        }

        var user = await userManager.FindByIdAsync(userId);
        if (user == null || !user.IsActive)
        {
            return Results.BadRequest(new { message = "User not found or inactive" });
        }

        // Revoke old refresh token and create new one
        await jwtService.RevokeRefreshTokenAsync(dto.RefreshToken);
        var newRefreshToken = await jwtService.CreateRefreshTokenAsync(user.Id);

        // Load user profile
        var profile = await context.UserProfiles.FirstOrDefaultAsync(p => p.UserId == user.Id);

        if (profile == null)
        {
            return Results.Problem("User profile not found");
        }

        // Generate new access token
        var roles = await userManager.GetRolesAsync(user);
        var newAccessToken = jwtService.GenerateAccessToken(user, roles);

        var response = new AuthResponseDto(
            newAccessToken,
            newRefreshToken.Token,
            user.Id,
            user.Email!,
            profile.DisplayName,
            roles.ToList()
        );

        return Results.Ok(response);
    }

    // Confirm Eamil
    private static async Task<IResult> ConfirmEmail(
        string userId,
        string token,
        UserManager<ApplicationUser> userManager)
    {
        var user = await userManager.FindByIdAsync(userId);
        if (user == null)
        {
            return Results.BadRequest(new { message = "Invalid user ID" });
        }

        var result = await userManager.ConfirmEmailAsync(user, token);
        if (!result.Succeeded)
        {
            return Results.BadRequest(new { errors = result.Errors.Select(e => e.Description) });
        }

        return Results.Ok(new { message = "Email confirmed succesfully"});
    }

    // Forgot Pasaword
    private static async Task<IResult> ForgotPassword(
        ForgotPasswordDto dto,
        UserManager<ApplicationUser> userManager,
        IEmailService emailService,
        IConfiguration configuration)
    {
        var user = await userManager.FindByEmailAsync(dto.Email);

        if (user == null || !await userManager.IsEmailConfirmedAsync(user))
        {
            return Results.Ok(new { message = "If the email exists, a reset link has been sent" });
        }

        var resetToken = await userManager.GeneratePasswordResetTokenAsync(user);
        var frontendUrl = configuration["AppUrls:FrontendUrl"];
        var resetLink = $"{frontendUrl}/auth/reset-password?email={Uri.EscapeDataString(dto.Email)}&token={Uri.EscapeDataString(resetToken)}";

        await emailService.SendPasswordResetAsync(user.Email!, resetLink);

        return Results.Ok(new { message = "If the email exists, a reset link has been sent"});
    }

    private static async Task<IResult> ResetPassword(
        ResetPasswordDto dto,
        UserManager<ApplicationUser> userManager)
    {
        var user = await userManager.FindByEmailAsync(dto.Email);
        if (user == null)
        {
            return Results.BadRequest(new { message = "Invalid request" });
        }

        var result = await userManager.ResetPasswordAsync(user, dto.Token, dto.NewPassword);
        if (!result.Succeeded)
        {
            return Results.BadRequest(new { errors = result.Errors.Select(e => e.Description) });
        }

        return Results.Ok(new { message = "Password reset successfully"});
    }

    private static async Task<IResult> ExternalLogin(
        string provider,
        string? returnUrl,
        SignInManager<ApplicationUser> signInManager,
        IConfiguration configuration)
    {
        var redirectUrl = $"{configuration["AppUrls:ApiUrl"]}/auth/external-login-callback?returnUrl={returnUrl}";
        var properties = signInManager.ConfigureExternalAuthenticationProperties(provider, redirectUrl);
        return Results.Challenge(properties, new[] { provider });
    }

    private static async Task<IResult> ExternalLoginCallback(
        string? returnUrl,
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        IJwtService jwtService,
        IConfiguration configuration,
        BookExchangeContext context,
        HttpContext httpContext)  // Add HttpContext parameter
    {
        // Log all cookies received
        // Console.WriteLine("=== Cookies in external-login-callback ===");
        // foreach (var cookie in httpContext.Request.Cookies)
        // {
        //     Console.WriteLine($"Cookie: {cookie.Key} = {cookie.Value}");
        // }
        
        // Diagnostic logging for external login authentication result
        
        // var authResult = await httpContext.AuthenticateAsync(Microsoft.AspNetCore.Identity.IdentityConstants.ExternalScheme);
        // Console.WriteLine($"AuthenticateAsync Succeeded: {authResult.Succeeded}");
        // Console.WriteLine($"Failure: {authResult.Failure}");
        // Console.WriteLine($"Principal null: {authResult.Principal == null}");
        // Console.WriteLine($"Properties null: {authResult.Properties == null}");
        // if (authResult.Properties?.Items != null)
        // {
        //     foreach (var kvp in authResult.Properties.Items)
        //         Console.WriteLine($"Property: {kvp.Key} = {kvp.Value}");
        // }

        var info = await signInManager.GetExternalLoginInfoAsync();
        if (info == null)
        {
            return Results.Redirect($"{configuration["AppUrls:FrontendUrl"]}/auth/callback?error=external_auth_failed");
        }

        // Try to sign in with external login provider
        var result = await signInManager.ExternalLoginSignInAsync(info.LoginProvider, info.ProviderKey, isPersistent: false);

        ApplicationUser? user;

        if (result.Succeeded)
        {
            // User already has account with this external provider
            user = await userManager.FindByLoginAsync(info.LoginProvider, info.ProviderKey) ?? throw new Exception("User not found after successful external login");
        }
        else
        {
            // Create new account
            var email = info.Principal.FindFirstValue(System.Security.Claims.ClaimTypes.Email);
            if (email == null)
            {
                return Results.Redirect($"{configuration["AppUrls:FrontendUrl"]}/auth/callback?error=no_email");
            }

            user = await userManager.FindByEmailAsync(email);

            if (user == null)
            {
                // Create new user (auth only)
                user = new ApplicationUser
                {
                    UserName = email,
                    Email = email,
                    EmailConfirmed = true, // Email verified by external provider
                    CreatedAt = DateTime.UtcNow,
                };

                var createResult = await userManager.CreateAsync(user);
                if (!createResult.Succeeded)
                {
                    return Results.Redirect($"{configuration["AppUrls:FrontendUrl"]}/auth/callback?error=user_creation_failed");
                }

                // Create user profile
                var givenName = info.Principal.FindFirstValue(System.Security.Claims.ClaimTypes.GivenName) ?? "User";
                var surname = info.Principal.FindFirstValue(System.Security.Claims.ClaimTypes.Surname) ?? "";
                var displayName = email.Split('@')[0];

                var profile = new UserProfile
                {
                    UserId = user.Id,
                    FirstName = givenName,
                    LastName = surname,
                    DisplayName = displayName,
                    CreatedAt = DateTime.UtcNow
                };

                context.UserProfiles.Add(profile);
                await context.SaveChangesAsync();

                await userManager.AddToRoleAsync(user, "User");
                
            }

            // Link external login to user account
            await userManager.AddLoginAsync(user, info);
        }

        // Generate tokens
        var roles = await userManager.GetRolesAsync(user);
        var accessToken = jwtService.GenerateAccessToken(user, roles);
        var refreshToken = await jwtService.CreateRefreshTokenAsync(user.Id);

        // Redirect to frontend with tokens
        var frontendUrl = configuration["AppUrls:FrontendUrl"];
        return Results.Redirect($"{frontendUrl}/auth/callback?accessToken={accessToken}&refreshToken={refreshToken.Token}");
    }

    private static async Task<IResult> AssignRole(
        AssignRoleDto dto,
        UserManager<ApplicationUser> userManager)
    {
        var user = await userManager.FindByIdAsync(dto.UserId);
        if (user == null)
        {
            return Results.NotFound(new { message = "User not found" });
        }

        var result = await userManager.AddToRoleAsync(user, dto.UserId);
        if (!result.Succeeded)
        {
            return Results.BadRequest(new { errors = result.Errors.Select(e => e.Description) });
        }

        return Results.Ok(new { message = $"Role '{dto.RoleName}' assigned to user" });
    } 

    private static async Task<IResult> RemoveRole(
        AssignRoleDto dto,
        UserManager<ApplicationUser> userManager)
    {
        var user = await userManager.FindByIdAsync(dto.UserId);
        if (user == null)
        {
            return Results.NotFound(new { message = "User not found" });
        }

        var result = await userManager.RemoveFromRoleAsync(user, dto.RoleName);
        if (!result.Succeeded)
        {
            return Results.BadRequest(new { errors = result.Errors.Select(e => e.Description) });
        }

        return Results.Ok(new { message = $"Role '{dto.RoleName}' removed from user" });
    }
}


