using Autofac;
using Autofac.Extras.DynamicProxy;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using multiple.datacenter.template.ServiceExtensions;
using Xunit;

namespace multiple.datacenter.template.Tests
{
    public sealed class ServiceAopTests
    {
        public interface IDemoAopService
        {
            Task ThrowAsync();
            Task<int> SucceedAsync(int value);
            Task<int> ThrowWithResultAsync();
        }

        public sealed class DemoAopService : IDemoAopService
        {
            public async Task ThrowAsync()
            {
                await Task.Yield();
                throw new InvalidOperationException("void-task-boom");
            }

            public async Task<int> SucceedAsync(int value)
            {
                await Task.Yield();
                return value * 2;
            }

            public async Task<int> ThrowWithResultAsync()
            {
                await Task.Yield();
                throw new ArgumentException("generic-task-boom");
            }
        }

        private static IDemoAopService CreateInterceptedService()
        {
            var builder = new ContainerBuilder();
            builder.RegisterInstance<ILogger<ServiceAOP>>(NullLogger<ServiceAOP>.Instance);
            builder.RegisterType<ServiceAOP>();
            builder.RegisterType<DemoAopService>()
                .As<IDemoAopService>()
                .EnableInterfaceInterceptors()
                .InterceptedBy(typeof(ServiceAOP));

            return builder.Build().Resolve<IDemoAopService>();
        }

        [Fact]
        public async Task Intercept_TaskWithoutReturnValue_PropagatesException()
        {
            var service = CreateInterceptedService();
            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => service.ThrowAsync());
            Assert.Equal("void-task-boom", ex.Message);
        }

        [Fact]
        public async Task Intercept_TaskWithReturnValue_ReturnsValueAndPropagatesException()
        {
            var service = CreateInterceptedService();

            var result = await service.SucceedAsync(21);
            Assert.Equal(42, result);

            var ex = await Assert.ThrowsAsync<ArgumentException>(() => service.ThrowWithResultAsync());
            Assert.Equal("generic-task-boom", ex.Message);
        }
    }
}
