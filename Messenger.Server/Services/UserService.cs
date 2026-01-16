using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Messenger.Core;
using Messenger.Core.Models;
using Messenger.Data.Repositories;
using Microsoft.AspNetCore.Authorization;
using UserStatus = Messenger.Core.UserStatus;

namespace Messenger.Server.Services
{
    [Authorize]
    public class UserService : Core.UserService.UserServiceBase
    {
        private readonly IUserRepository _userRepository;
        
        public UserService(IUserRepository userRepository)
        {
            _userRepository = userRepository;
        }
        
        public override async Task<SearchUsersResponse> SearchUsers(SearchUsersRequest request, ServerCallContext context)
        {
            var page = request.Pagination?.PageNumber ?? 1;
            var pageSize = request.Pagination?.PageSize ?? 20;
            
            IEnumerable<Core.Models.User> users;
            
            if (!string.IsNullOrEmpty(request.Department))
            {
                users = await _userRepository.GetByDepartmentAsync(request.Department);
            }
            else
            {
                users = await _userRepository.SearchAsync(request.Query, page, pageSize);
            }
            
            var totalCount = users.Count();
            var pagedUsers = users.Skip((page - 1) * pageSize).Take(pageSize);
            
            var response = new SearchUsersResponse
            {
                Users = { pagedUsers.Select(MapToUserProfileProto) },
                Pagination = new PaginationResponse
                {
                    TotalCount = totalCount,
                    TotalPages = (int)Math.Ceiling(totalCount / (double)pageSize),
                    CurrentPage = page
                }
            };
            
            return response;
        }
        
        public override async Task<UserProfile> GetUserProfile(GetUserProfileRequest request, ServerCallContext context)
        {
            var userId = Guid.Parse(request.UserId);
            var user = await _userRepository.GetByIdAsync(userId);
            
            if (user == null)
            {
                throw new RpcException(new Status(StatusCode.NotFound, "User not found"));
            }
            
            return MapToUserProfileProto(user);
        }
        
        public override async Task<UserProfile> UpdateProfile(UpdateProfileRequest request, ServerCallContext context)
        {
            var userId = GetUserId(context);
            var user = await _userRepository.GetByIdAsync(userId);
            
            if (user == null)
            {
                throw new RpcException(new Status(StatusCode.NotFound, "User not found"));
            }
            
            if (!string.IsNullOrEmpty(request.FirstName))
                user.FirstName = request.FirstName;
            
            if (!string.IsNullOrEmpty(request.LastName))
                user.LastName = request.LastName;
            
            if (!string.IsNullOrEmpty(request.Email))
                user.Email = request.Email;
            
            if (!string.IsNullOrEmpty(request.Department))
                user.Department = request.Department;
            
            if (!string.IsNullOrEmpty(request.Position))
                user.Position = request.Position;
            
            if (!string.IsNullOrEmpty(request.AvatarUrl))
                user.AvatarUrl = request.AvatarUrl;
            
            if (request.Status != 0)
                user.Status = (Core.Models.UserStatus)request.Status;
            
            await _userRepository.UpdateAsync(user);
            
            return MapToUserProfileProto(user);
        }
        
        public override async Task<StatusResponse> ChangePassword(ChangePasswordRequest request, ServerCallContext context)
        {
            var userId = GetUserId(context);
            var user = await _userRepository.GetByIdAsync(userId);
            
            if (user == null)
            {
                throw new RpcException(new Status(StatusCode.NotFound, "User not found"));
            }
            
            if (!BCrypt.Net.BCrypt.Verify(request.OldPassword, user.PasswordHash))
            {
                throw new RpcException(new Status(StatusCode.PermissionDenied, "Invalid old password"));
            }
            
            user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.NewPassword);
            await _userRepository.UpdateAsync(user);
            
            return new StatusResponse
            {
                Success = true,
                Message = "Password changed successfully"
            };
        }
        
        public override async Task<GetUsersStatusResponse> GetUsersStatus(GetUsersStatusRequest request, ServerCallContext context)
        {
            var response = new GetUsersStatusResponse();
            
            foreach (var userIdStr in request.UserIds)
            {
                if (Guid.TryParse(userIdStr, out var userId))
                {
                    var user = await _userRepository.GetByIdAsync(userId);
                    if (user != null)
                    {
                        response.Statuses.Add(new GetUsersStatusResponse.Types.UserStatus
                        {
                            UserId = userIdStr,
                            Status = (UserStatus)user.Status,
                            LastSeen = Timestamp.FromDateTime(DateTime.SpecifyKind(user.LastSeen, DateTimeKind.Utc))
                        });
                    }
                }
            }
            
            return response;
        }
        
        public override async Task<GetDepartmentUsersResponse> GetDepartmentUsers(GetDepartmentUsersRequest request, ServerCallContext context)
        {
            var page = request.Pagination?.PageNumber ?? 1;
            var pageSize = request.Pagination?.PageSize ?? 50;
            
            var users = await _userRepository.GetByDepartmentAsync(request.Department);
            var totalCount = users.Count();
            var pagedUsers = users.Skip((page - 1) * pageSize).Take(pageSize);
            
            return new GetDepartmentUsersResponse
            {
                Users = { pagedUsers.Select(MapToUserProfileProto) },
                Pagination = new PaginationResponse
                {
                    TotalCount = totalCount,
                    TotalPages = (int)Math.Ceiling(totalCount / (double)pageSize),
                    CurrentPage = page
                }
            };
        }
        
        private Guid GetUserId(ServerCallContext context)
        {
            var userIdClaim = context.GetHttpContext().User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (string.IsNullOrEmpty(userIdClaim))
            {
                throw new RpcException(new Status(StatusCode.Unauthenticated, "User not authenticated"));
            }
            
            return Guid.Parse(userIdClaim);
        }
        
        private UserProfile MapToUserProfileProto(Core.Models.User user)
        {
            return new UserProfile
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
                Status = (UserStatus)user.Status,
                LastSeen = Timestamp.FromDateTime(DateTime.SpecifyKind(user.LastSeen, DateTimeKind.Utc)),
                CreatedAt = Timestamp.FromDateTime(DateTime.SpecifyKind(user.CreatedAt, DateTimeKind.Utc))
            };
        }
    }
}