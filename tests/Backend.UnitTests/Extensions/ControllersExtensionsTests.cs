using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using RBBH.ConnectedParties.IoC.Extensions.Controllers;
using RBBH.ConnectedParties.Localization;

namespace UnitTests.Extensions
{
    public class ControllersExtensionsTests
    {
        [Fact]
        public void InvalidModelStateResponseFactory_UnresolvableFieldKey_UsesLocalizedGenericFieldName()
        {
            var services = new ServiceCollection();
            services.AddControllersExtension();
            var options = services.BuildServiceProvider().GetRequiredService<IOptions<ApiBehaviorOptions>>().Value;

            var modelState = new ModelStateDictionary();
            modelState.AddModelError("dto", "some error");
            var actionContext = new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor(), modelState);

            var result = Assert.IsType<BadRequestObjectResult>(options.InvalidModelStateResponseFactory!(actionContext));
            var problem = Assert.IsType<ValidationProblemDetails>(result.Value);
            Assert.Contains(BackendMessages.Message("validation.field.generic"), problem.Errors.Keys);
        }
    }
}
