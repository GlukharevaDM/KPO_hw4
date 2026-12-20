using Shared.Domain;

namespace Payments.Domain;

public sealed record Account(
    UserId UserId,
    Money Balance);
