using Microsoft.Extensions.DependencyInjection;
using OrderFlow.Application.Interfaces.Repositories;

namespace OrderFlow.Tests.Fakes;

internal sealed class FakeScopeFactory : IServiceScopeFactory
{
    private readonly IOrderRepository _repository;

    public FakeScopeFactory(IOrderRepository repository)
    {
        _repository = repository;
    }

    public IServiceScope CreateScope()
    {
        var services = new ServiceCollection();
        services.AddSingleton(_repository);
        return services.BuildServiceProvider().CreateScope();
    }
}
