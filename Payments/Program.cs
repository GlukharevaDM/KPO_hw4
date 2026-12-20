using Npgsql;
using Payments;
using Payments.Application;
using Payments.Infrastructure;
using Shared.Infrastructure;
using Shared.Messaging;
using Shared.Web;

var builder = WebApplication.CreateBuilder(args);

builder.AddMarketService<PaymentRequested>(Queues.Requests);

builder.Services.AddSingleton<
    IAccountRepository, AccountRepository>();

builder.Services.AddSingleton<
    IPaymentRepository, PaymentRepository>();

builder.Services.AddSingleton<AccountService>();

builder.Services.AddSingleton<
    IMessageHandler<PaymentRequested>,
    PaymentRequestHandler>();

var app = builder.Build();

await Sql.InitializeAsync(
    app.Services.GetRequiredService<NpgsqlDataSource>(),
    PaymentsSchema.Sql);

app.UseExceptionHandler();
app.MapHealthChecks("/health");
app.MapAccounts();

await app.RunAsync();
