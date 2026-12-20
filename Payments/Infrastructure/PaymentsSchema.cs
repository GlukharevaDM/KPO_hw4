using Shared.Messaging;

namespace Payments.Infrastructure;

public static class PaymentsSchema
{
    public const string Sql = """
        CREATE TABLE IF NOT EXISTS accounts (
            user_id uuid PRIMARY KEY,
            balance bigint NOT NULL DEFAULT 0 CHECK (
                balance >= 0 AND balance <= 100000000000000
            )
        );

        CREATE TABLE IF NOT EXISTS payments (
            order_id uuid PRIMARY KEY,
            user_id uuid NOT NULL,
            amount bigint NOT NULL CHECK (
                amount > 0 AND amount <= 100000000000000
            ),
            success boolean NOT NULL DEFAULT false,
            reason text NOT NULL DEFAULT '',
            processed_at timestamptz NOT NULL DEFAULT now()
        );
        """ + Inbox.Schema + Outbox.Schema;
}
