using System.Linq.Expressions;

namespace MiniErp.Application.Features.Users;

public record UserDto(int Id, string Username, string FullName, string? Email, UserRole Role, bool IsActive, DateTime CreatedAt);

public record GetUsersQuery : PagedRequest, IRequest<PagedResult<UserDto>>
{
    public UserRole? Role { get; init; }
}
public record GetUserByIdQuery(int Id) : IRequest<UserDto>;
public record CreateUserCommand(string Username, string Password, string FullName, string? Email, UserRole Role, bool IsActive) : IRequest<UserDto>;
/// <summary>Password để trống = giữ mật khẩu cũ.</summary>
public record UpdateUserCommand(int Id, string FullName, string? Email, UserRole Role, bool IsActive, string? Password) : IRequest<UserDto>;
public record DeleteUserCommand(int Id) : IRequest;

public class CreateUserValidator : AbstractValidator<CreateUserCommand>
{
    public CreateUserValidator()
    {
        RuleFor(x => x.Username).NotEmpty().Length(3, 50).Matches("^[a-zA-Z0-9_.]+$");
        RuleFor(x => x.Password).NotEmpty().MinimumLength(8);
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Email).EmailAddress().When(x => !string.IsNullOrEmpty(x.Email));
        RuleFor(x => x.Role).IsInEnum();
    }
}
public class UpdateUserValidator : AbstractValidator<UpdateUserCommand>
{
    public UpdateUserValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Email).EmailAddress().When(x => !string.IsNullOrEmpty(x.Email));
        RuleFor(x => x.Password).MinimumLength(8).When(x => !string.IsNullOrEmpty(x.Password));
        RuleFor(x => x.Role).IsInEnum();
    }
}

public class UserHandlers(IAppDbContext db, IPasswordHasher hasher, ICurrentUser current) :
    IRequestHandler<GetUsersQuery, PagedResult<UserDto>>,
    IRequestHandler<GetUserByIdQuery, UserDto>,
    IRequestHandler<CreateUserCommand, UserDto>,
    IRequestHandler<UpdateUserCommand, UserDto>,
    IRequestHandler<DeleteUserCommand>
{
    private static readonly Dictionary<string, Expression<Func<AppUser, object>>> Sort = new()
    {
        ["id"] = x => x.Id, ["username"] = x => x.Username, ["fullName"] = x => x.FullName, ["role"] = x => x.Role
    };

    private static readonly Expression<Func<AppUser, UserDto>> ToDto =
        u => new UserDto(u.Id, u.Username, u.FullName, u.Email, u.Role, u.IsActive, u.CreatedAt);

    public Task<PagedResult<UserDto>> Handle(GetUsersQuery r, CancellationToken ct)
    {
        var q = db.Users.AsNoTracking();
        if (r.Role.HasValue) q = q.Where(x => x.Role == r.Role);
        if (!string.IsNullOrWhiteSpace(r.Search)) q = q.Where(x => x.Username.Contains(r.Search) || x.FullName.Contains(r.Search));
        return q.OrderByKey(r.SortBy, r.SortDesc, Sort, "id").Select(ToDto).ToPagedAsync(r, ct);
    }

    public async Task<UserDto> Handle(GetUserByIdQuery r, CancellationToken ct) =>
        await db.Users.AsNoTracking().Where(x => x.Id == r.Id).Select(ToDto).FirstOrDefaultAsync(ct)
        ?? throw new NotFoundException("User", r.Id);

    public async Task<UserDto> Handle(CreateUserCommand r, CancellationToken ct)
    {
        var username = r.Username.Trim().ToLowerInvariant();
        if (await db.Users.AnyAsync(u => u.Username == username, ct)) throw new ConflictException($"Username '{username}' đã tồn tại.");
        var e = new AppUser
        {
            Username = username, PasswordHash = hasher.Hash(r.Password), FullName = r.FullName.Trim(),
            Email = r.Email, Role = r.Role, IsActive = r.IsActive
        };
        db.Users.Add(e);
        await db.SaveChangesAsync(ct);
        return await Handle(new GetUserByIdQuery(e.Id), ct);
    }

    public async Task<UserDto> Handle(UpdateUserCommand r, CancellationToken ct)
    {
        var e = await db.Users.FindAsync([r.Id], ct) ?? throw new NotFoundException("User", r.Id);
        if (e.Id == current.UserId && (!r.IsActive || r.Role != UserRole.Admin) && e.Role == UserRole.Admin)
            throw new ConflictException("Không thể tự khoá hoặc tự hạ quyền tài khoản Admin đang đăng nhập.");
        e.FullName = r.FullName.Trim(); e.Email = r.Email; e.Role = r.Role; e.IsActive = r.IsActive;
        if (!string.IsNullOrEmpty(r.Password)) e.PasswordHash = hasher.Hash(r.Password);
        await db.SaveChangesAsync(ct);
        return await Handle(new GetUserByIdQuery(e.Id), ct);
    }

    public async Task Handle(DeleteUserCommand r, CancellationToken ct)
    {
        var e = await db.Users.FindAsync([r.Id], ct) ?? throw new NotFoundException("User", r.Id);
        if (e.Id == current.UserId) throw new ConflictException("Không thể xoá chính mình.");
        db.Users.Remove(e);
        await db.SaveChangesAsync(ct);
    }
}
