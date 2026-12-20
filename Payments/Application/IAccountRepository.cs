using Payments.Domain;
using Shared.Domain;

namespace Payments.Application;

public interface IAccountRepository
{
    Task<bool> CreateAsync(
        UserId userId,
        CancellationToken ct);

    Task<Account?> GetAsync(
        UserId userId,
        CancellationToken ct);

    Task<Account?> TopUpAsync(
        UserId userId,
        Money amount,
        CancellationToken ct);
}
