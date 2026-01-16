using System;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Messenger.Core;
using Messenger.Core.Models;
using Messenger.Data.Repositories;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using User = Messenger.Core.Models.User;
using UserStatus = Messenger.Core.Models.UserStatus;

namespace Messenger.Server.Services
{
    public class AuthService : Core.AuthService.AuthServiceBase
    {
        private readonly IUserRepository _userRepository;
        private readonly IConfiguration _configuration;
        
        public AuthService(IUserRepository userRepository, IConfiguration configuration)
        {
            _userRepository = userRepository;
            _configuration = configuration;
        }
        
        public override async Task<AuthResponse> Register(RegisterRequest request, ServerCallContext context)
        {
            var exists = await _userRepository.ExistsAsync(request.Username, request.Email);
            if (exists)
            {
                throw new RpcException(new Status(StatusCode.AlreadyExists, "User already exists"));
            }
            
            var user = new User
            {
                Id = Guid.NewGuid(),
                Username = request.Username,
                Email = request.Email,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password),
                FirstName = request.FirstName,
                LastName = request.LastName,
                Department = request.Department,
                Position = request.Position,
                Status = UserStatus.Online,
                CreatedAt = DateTime.UtcNow
            };
            
            var createdUser = await _userRepository.AddAsync(user);
            
            var tokens = GenerateTokens(createdUser);
            
            return new AuthResponse
            {
                AccessToken = tokens.AccessToken,
                RefreshToken = tokens.RefreshToken,
                ExpiresIn = 3600,
                User = MapToUserProfile(createdUser)
            };
        }
        
        public override async Task<AuthResponse> Login(LoginRequest request, ServerCallContext context)
        {
            var user = await _userRepository.GetByUsernameAsync(request.Username);
            if (user == null)
            {
                throw new RpcException(new Status(StatusCode.Unauthenticated, "Invalid username or password"));
            }
            
            if (!BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
            {
                throw new RpcException(new Status(StatusCode.Unauthenticated, "Invalid username or password"));
            }
            
            user.Status = UserStatus.Online;
            user.LastSeen = DateTime.UtcNow;
            await _userRepository.UpdateAsync(user);
            
            var tokens = GenerateTokens(user);
            
            return new AuthResponse
            {
                AccessToken = tokens.AccessToken,
                RefreshToken = tokens.RefreshToken,
                ExpiresIn = 3600,
                User = MapToUserProfile(user)
            };
        }
        
        public override async Task<AuthResponse> RefreshToken(RefreshTokenRequest request, ServerCallContext context)
        {
            var user = await _userRepository.GetByRefreshTokenAsync(request.RefreshToken);
            if (user == null)
            {
                throw new RpcException(new Status(StatusCode.Unauthenticated, "Invalid refresh token"));
            }
            
            var tokens = GenerateTokens(user);
            
            return new AuthResponse
            {
                AccessToken = tokens.AccessToken,
                RefreshToken = tokens.RefreshToken,
                ExpiresIn = 3600,
                User = MapToUserProfile(user)
            };
        }
        
        public override async Task<Core.StatusResponse> Logout(LogoutRequest request, ServerCallContext context)
        {
            try
            {
                var principal = GetPrincipalFromToken(request.AccessToken);
                var userId = principal?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                
                if (!string.IsNullOrEmpty(userId) && Guid.TryParse(userId, out var userGuid))
                {
                    var user = await _userRepository.GetByIdAsync(userGuid);
                    if (user != null)
                    {
                        user.Status = UserStatus.Offline;
                        user.LastSeen = DateTime.UtcNow;
                        user.RefreshToken = null;
                        await _userRepository.UpdateAsync(user);
                    }
                }
            }
            catch
            {
                // Игнорируем ошибки при logout
            }
            
            return new Core.StatusResponse
            {
                Success = true,
                Message = "Logged out successfully"
            };
        }
        
        public override Task<ValidateTokenResponse> ValidateToken(ValidateTokenRequest request, ServerCallContext context)
        {
            try
            {
                var principal = GetPrincipalFromToken(request.Token);
                var userId = principal?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                var username = principal?.FindFirst(ClaimTypes.Name)?.Value;
                
                return Task.FromResult(new ValidateTokenResponse
                {
                    IsValid = userId != null,
                    UserId = userId ?? "",
                    Username = username ?? ""
                });
            }
            catch
            {
                return Task.FromResult(new ValidateTokenResponse
                {
                    IsValid = false
                });
            }
        }
        
        private (string AccessToken, string RefreshToken) GenerateTokens(User user)
        {
            var jwtSettings = _configuration.GetSection("JwtSettings");
            var secretKey = jwtSettings["SecretKey"] ?? "YourSuperSecretKeyHereWithAtLeast32CharactersLong";
            var issuer = jwtSettings["Issuer"] ?? "MessengerServer";
            var audience = jwtSettings["Audience"] ?? "MessengerClient";
            
            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey));
            var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
            
            var claims = new[]
            {
                new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
                new Claim(ClaimTypes.Name, user.Username),
                new Claim(ClaimTypes.Email, user.Email),
                new Claim(ClaimTypes.GivenName, user.FirstName ?? ""),
                new Claim(ClaimTypes.Surname, user.LastName ?? ""),
                new Claim("Department", user.Department ?? ""),
                new Claim("Position", user.Position ?? "")
            };
            
            var token = new JwtSecurityToken(
                issuer: issuer,
                audience: audience,
                claims: claims,
                expires: DateTime.UtcNow.AddHours(1),
                signingCredentials: credentials
            );
            
            var refreshToken = GenerateRefreshToken();
            
            user.RefreshToken = refreshToken;
            _userRepository.UpdateAsync(user).Wait();
            
            return (
                new JwtSecurityTokenHandler().WriteToken(token),
                refreshToken
            );
        }
        
        private string GenerateRefreshToken()
        {
            var randomNumber = new byte[32];
            using var rng = RandomNumberGenerator.Create();
            rng.GetBytes(randomNumber);
            return Convert.ToBase64String(randomNumber);
        }
        
        private ClaimsPrincipal? GetPrincipalFromToken(string token)
        {
            var jwtSettings = _configuration.GetSection("JwtSettings");
            var secretKey = jwtSettings["SecretKey"] ?? "YourSuperSecretKeyHereWithAtLeast32CharactersLong";
            var issuer = jwtSettings["Issuer"] ?? "MessengerServer";
            var audience = jwtSettings["Audience"] ?? "MessengerClient";
            
            var tokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidateLifetime = false,
                ValidateIssuerSigningKey = true,
                ValidIssuer = issuer,
                ValidAudience = audience,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey))
            };
            
            try
            {
                var tokenHandler = new JwtSecurityTokenHandler();
                var principal = tokenHandler.ValidateToken(token, tokenValidationParameters, out var securityToken);
                
                if (securityToken is not JwtSecurityToken jwtSecurityToken || 
                    !jwtSecurityToken.Header.Alg.Equals(SecurityAlgorithms.HmacSha256, StringComparison.InvariantCultureIgnoreCase))
                {
                    return null;
                }
                
                return principal;
            }
            catch
            {
                return null;
            }
        }
        
        private Core.UserProfile MapToUserProfile(User user)
        {
            return new Core.UserProfile
            {
                Id = user.Id.ToString(),
                Username = user.Username,
                Email = user.Email,
                FirstName = user.FirstName ?? "",
                LastName = user.LastName ?? "",
                FullName = user.FullName,
                Department = user.Department ?? "",
                Position = user.Position ?? "",
                AvatarUrl = user.AvatarUrl ?? "",
                Status = (Core.UserStatus)user.Status,
                LastSeen = Timestamp.FromDateTime(DateTime.SpecifyKind(user.LastSeen, DateTimeKind.Utc)),
                CreatedAt = Timestamp.FromDateTime(DateTime.SpecifyKind(user.CreatedAt, DateTimeKind.Utc))
            };
        }
    }
}