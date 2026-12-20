using Payments.Domain;

namespace Payments.Application;

public sealed record TopUpRequest(decimal Amount);

public sealed record AccountDto(
    Guid UserId,
    decimal Balance)
{
    public static AccountDto FromDomain(Account account)
    {
        return new AccountDto(
            account.UserId.Value,
            account.Balance.Rubles);
    }
}
