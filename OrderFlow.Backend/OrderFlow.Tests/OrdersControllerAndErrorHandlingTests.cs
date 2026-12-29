using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using OrderFlow.API.Controllers;
using OrderFlow.API.Middleware;
using OrderFlow.Application.Exceptions;
using OrderFlow.Application.Services;
using OrderFlow.Tests.Fakes;
using Xunit;

namespace OrderFlow.Tests;

public class OrdersControllerAndErrorHandlingTests
{
    [Fact]
    public async Task GetOrderById_WhenOrderDoesNotExist_Returns404ProblemDetails()
    {
        var repo = new FakeOrderRepository();
        var publisher = new FakeMessagePublisher();
        var service = new OrderService(repo, publisher, NullLogger<OrderService>.Instance);
        var controller = new OrdersController(service)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext()
            }
        };
        var missingId = Guid.NewGuid();
        controller.HttpContext.Request.Path = $"/api/orders/{missingId}";

        var result = await controller.GetOrderById(missingId, CancellationToken.None);

        var notFound = Assert.IsType<NotFoundObjectResult>(result);
        var problem = Assert.IsType<ProblemDetails>(notFound.Value);
        Assert.Equal(StatusCodes.Status404NotFound, problem.Status);
        Assert.Equal("Order not found", problem.Title);
        Assert.Contains(missingId.ToString(), problem.Detail);
    }

    private static (GlobalExceptionHandler Handler, ServiceProvider Provider) CreateHandler()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddOptions();
        services.AddProblemDetails();
        var provider = services.BuildServiceProvider();

        var handler = new GlobalExceptionHandler(
            provider.GetRequiredService<IProblemDetailsService>(),
            NullLogger<GlobalExceptionHandler>.Instance);

        return (handler, provider);
    }

    [Fact]
    public async Task GlobalExceptionHandler_UnhandledException_Returns500WithoutInternalDetails()
    {
        var (handler, provider) = CreateHandler();
        await using var _ = provider;

        var context = new DefaultHttpContext
        {
            RequestServices = provider
        };
        context.Request.Path = "/api/orders";
        context.Response.Body = new MemoryStream();

        var handled = await handler.TryHandleAsync(
            context,
            new InvalidOperationException("Sensitive database password or stack info"),
            CancellationToken.None);

        Assert.True(handled);
        Assert.Equal(StatusCodes.Status500InternalServerError, context.Response.StatusCode);

        context.Response.Body.Position = 0;
        var body = await new StreamReader(context.Response.Body).ReadToEndAsync();
        Assert.DoesNotContain("Sensitive database password", body);
        Assert.Contains("An unexpected error occurred", body);
    }

    [Fact]
    public async Task GlobalExceptionHandler_OrderValidationException_Returns400WithErrors()
    {
        var (handler, provider) = CreateHandler();
        await using var _ = provider;

        var context = new DefaultHttpContext
        {
            RequestServices = provider
        };
        context.Request.Path = "/api/orders";
        context.Response.Body = new MemoryStream();

        var handled = await handler.TryHandleAsync(
            context,
            new OrderValidationException("CustomerEmail", "Customer email must be a valid email address."),
            CancellationToken.None);

        Assert.True(handled);
        Assert.Equal(StatusCodes.Status400BadRequest, context.Response.StatusCode);

        context.Response.Body.Position = 0;
        var body = await new StreamReader(context.Response.Body).ReadToEndAsync();
        Assert.Contains("CustomerEmail", body);
        Assert.Contains("Customer email must be a valid email address.", body);
    }

    [Fact]
    public async Task GlobalExceptionHandler_OrderNotFoundException_Returns404()
    {
        var (handler, provider) = CreateHandler();
        await using var _ = provider;

        var context = new DefaultHttpContext
        {
            RequestServices = provider
        };
        context.Request.Path = "/api/orders/123";
        context.Response.Body = new MemoryStream();

        var orderId = Guid.NewGuid();
        var handled = await handler.TryHandleAsync(
            context,
            new OrderNotFoundException(orderId),
            CancellationToken.None);

        Assert.True(handled);
        Assert.Equal(StatusCodes.Status404NotFound, context.Response.StatusCode);
    }
}
