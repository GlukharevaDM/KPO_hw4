using Microsoft.AspNetCore.Mvc;
using Payments.Application;

namespace Payments;

public static class AccountEndpoints
{
    public static void MapAccounts(this WebApplication app)
    {
        var group = app.MapGroup("/accounts");

        group.MapPost("/", async (
            [FromQuery(Name = "user_id")] Guid userId,
            AccountService service,
            CancellationToken ct) =>
        {
            var account = await service.CreateAsync(userId, ct);

            return Results.Created(
                $"/accounts/balance?user_id={userId}",
                account);
        });

        group.MapPost("/top-up", async (
            [FromQuery(Name = "user_id")] Guid userId,
            TopUpRequest request,
            AccountService service,
            CancellationToken ct) =>
            Results.Ok(await service.TopUpAsync(
                userId, request, ct)));

        group.MapGet("/balance", async (
            [FromQuery(Name = "user_id")] Guid userId,
            AccountService service,
            CancellationToken ct) =>
            Results.Ok(await service.GetAsync(userId, ct)));
    }
}
