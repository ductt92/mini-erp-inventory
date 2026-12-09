namespace MiniErp.Application.Features.Auth;

public record LoginCommand(string Username, string Password) : IRequest<LoginResult>;
public record CurrentUserDto(int Id, string Username, string FullName, UserRole Role);
public record LoginResult(string AccessToken, DateTime ExpiresAt, CurrentUserDto User);
public record GetCurrentUserQuery : IRequest<CurrentUserDto>;

public class LoginValidator : AbstractValidator<LoginCommand>
{
    public LoginValidator()
    {
        RuleFor(x => x.Username).NotEmpty();
        RuleFor(x => x.Password).NotEmpty();
    }
}

public class UnauthorizedException(string message) : Exception(message);

public class AuthHandlers(IAppDbContext db, IPasswordHasher hasher, IJwtTokenService jwt, ICurrentUser current) :
    IRequestHandler<LoginCommand, LoginResult>,
    IRequestHandler<GetCurrentUserQuery, CurrentUserDto>
{
    public async Task<LoginResult> Handle(LoginCommand r, CancellationToken ct)
    {
        var username = r.Username.Trim().ToLowerInvariant();
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Username == username, ct);
        // Cùng 1 thông báo cho sai user và sai mật khẩu để không lộ username nào tồn tại.
        if (user == null || !user.IsActive || !hasher.Verify(r.Password, user.PasswordHash))
            throw new UnauthorizedException("Sai tên đăng nhập hoặc mật khẩu.");
        var (token, expires) = jwt.CreateToken(user);
        return new LoginResult(token, expires, new CurrentUserDto(user.Id, user.Username, user.FullName, user.Role));
    }

    public async Task<CurrentUserDto> Handle(GetCurrentUserQuery r, CancellationToken ct)
    {
        var id = current.UserId ?? throw new UnauthorizedException("Chưa đăng nhập.");
        return await db.Users.AsNoTracking().Where(u => u.Id == id)
            .Select(u => new CurrentUserDto(u.Id, u.Username, u.FullName, u.Role)).FirstOrDefaultAsync(ct)
            ?? throw new NotFoundException("User", id);
    }
}
