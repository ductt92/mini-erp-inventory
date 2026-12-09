using FluentValidation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiniErp.Application.Common.Exceptions;
using MiniErp.Application.Features.Auth;
using MiniErp.Domain.Common;

namespace MiniErp.Api.Middleware;

/// <summary>Chuyển exception thành ProblemDetails (RFC 7807) với HTTP status phù hợp.</summary>
public class ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger, IHostEnvironment env)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (Exception ex) when (!context.Response.HasStarted)
        {
            var (status, title, detail, errors) = ex switch
            {
                ValidationException v => (400, "Dữ liệu không hợp lệ", null,
                    v.Errors.GroupBy(e => e.PropertyName).ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray())),
                UnauthorizedException => (401, "Chưa xác thực", ex.Message, null),
                ForbiddenAccessException => (403, "Không có quyền", ex.Message, null),
                NotFoundException => (404, "Không tìm thấy", ex.Message, null),
                ConflictException => (409, "Xung đột dữ liệu", ex.Message, null),
                DbUpdateConcurrencyException => (409, "Dữ liệu đã bị người khác thay đổi", "Vui lòng tải lại và thử lại.", null),
                DomainException => (422, "Vi phạm quy tắc nghiệp vụ", ex.Message, null),
                _ => (500, "Lỗi hệ thống", env.IsDevelopment() ? ex.ToString() : "Đã có lỗi xảy ra, vui lòng thử lại sau.", (Dictionary<string, string[]>?)null)
            };

            if (status >= 500) logger.LogError(ex, "Unhandled exception {Path}", context.Request.Path);
            else logger.LogInformation("{Status} {Path}: {Message}", status, context.Request.Path, ex.Message);

            var problem = errors != null
                ? new ValidationProblemDetails(errors) { Status = status, Title = title }
                : new ProblemDetails { Status = status, Title = title, Detail = detail };
            problem.Instance = context.Request.Path;
            problem.Extensions["traceId"] = context.TraceIdentifier;

            context.Response.StatusCode = status;
            context.Response.ContentType = "application/problem+json";
            await context.Response.WriteAsJsonAsync(problem, problem.GetType());
        }
    }
}

/// <summary>Gắn X-Correlation-Id cho mỗi request (nhận từ client hoặc tự sinh), đưa vào log scope và log thời gian xử lý.</summary>
public class CorrelationIdMiddleware(RequestDelegate next, ILogger<CorrelationIdMiddleware> logger)
{
    public const string Header = "X-Correlation-Id";

    public async Task InvokeAsync(HttpContext context)
    {
        var id = context.Request.Headers.TryGetValue(Header, out var v) && !string.IsNullOrWhiteSpace(v) ? v.ToString() : Guid.NewGuid().ToString("N");
        context.TraceIdentifier = id;
        context.Response.OnStarting(() => { context.Response.Headers[Header] = id; return Task.CompletedTask; });

        using (logger.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = id }))
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            await next(context);
            logger.LogInformation("{Method} {Path} -> {Status} in {Elapsed} ms", context.Request.Method,
                context.Request.Path, context.Response.StatusCode, sw.ElapsedMilliseconds);
        }
    }
}
