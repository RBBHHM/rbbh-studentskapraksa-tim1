using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using RBBH.ConnectedParties.Helpers;
using RBBH.ConnectedParties.Localization;

namespace UnitTests.Helpers
{
    public class RequireActorEmailAttributeTests
    {
        [Fact]
        public void OnActionExecuting_WithoutAuthenticatedEmail_ReturnsLocalizedProblemDetails()
        {
            var httpContext = new DefaultHttpContext();
            var actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());
            var context = new ActionExecutingContext(actionContext, [], new Dictionary<string, object?>(), new object());

            new RequireActorEmailAttribute().OnActionExecuting(context);

            var problem = Assert.IsType<ProblemDetails>(Assert.IsType<UnauthorizedObjectResult>(context.Result).Value);
            Assert.Equal(401, problem.Status);
            Assert.Equal(BackendMessages.Message("errors.actor.identity.incomplete.title"), problem.Title);
            Assert.Equal(BackendMessages.Message("errors.actor.identity.incomplete.detail"), problem.Detail);
        }
    }
}
