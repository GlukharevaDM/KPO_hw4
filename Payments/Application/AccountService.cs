using Payments.Domain;
using Shared.Domain;
using Shared.Web;

namespace Payments.Application;

public sealed class AccountService(
    IAccountRepository repository)
{
    public async Task<AccountDto> CreateAsync(
        Guid id,
        CancellationToken ct)
    {
        var userId = new UserId(id);

        if (!await repository.CreateAsync(userId, ct))
            throw new ApiException(409, "Account already exists.");

        return AccountDto.FromDomain(
            new Account(userId, Money.FromMinor(0)));
    }

    public async Task<AccountDto> GetAsync(
        Guid id,
        CancellationToken ct)
    {
        var account = await repository.GetAsync(
            new UserId(id), ct)
            ?? throw new ApiException(404, "Account not found.");

        return AccountDto.FromDomain(account);
    }

    public async Task<AccountDto> TopUpAsync(
        Guid id,
        TopUpRequest request,
        CancellationToken ct)
    {
        var account = await repository.TopUpAsync(
            new UserId(id),
            Money.Positive(request.Amount),
            ct)
            ?? throw new ApiException(404, "Account not found.");

        return AccountDto.FromDomain(account);
    }
}
