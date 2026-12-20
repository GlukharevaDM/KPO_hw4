using Npgsql;
using Orders;
using Orders.Application;
using Orders.Infrastructure;
using Shared.Infrastructure;
using Shared.Messaging;
using Shared.Web;

var builder = WebApplication.CreateBuilder(args);

builder.AddMarketService<PaymentCompleted>(Queues.Results);

builder.Services.AddSingleton<IOrderRepository, OrderRepository>();
builder.Services.AddSingleton<OrderService>();

builder.Services.AddSingleton<
    IMessageHandler<PaymentCompleted>,
    PaymentResultHandler>();

var app = builder.Build();

await Sql.InitializeAsync(
    app.Services.GetRequiredService<NpgsqlDataSource>(),
    OrderRepository.Schema);

app.UseExceptionHandler();
app.MapHealthChecks("/health");
app.MapOrders();

await app.RunAsync();
