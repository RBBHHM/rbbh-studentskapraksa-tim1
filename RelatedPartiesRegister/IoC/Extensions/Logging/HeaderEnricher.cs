using RBBH.ConnectedParties.Helpers.Constants;
using Serilog.Core;
using Serilog.Events;

namespace RBBH.ConnectedParties.IoC.Extensions.Logging
{
    public class HeaderEnricher : ILogEventEnricher
    {
        private readonly IHttpContextAccessor _httpContextAccessor;

        public HeaderEnricher(IHttpContextAccessor httpContextAccessor)
        {
            _httpContextAccessor = httpContextAccessor;
        }

        public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
        {
            var correlationId = SafeRequestLog.CorrelationId(_httpContextAccessor.HttpContext);
            if (correlationId is not null)
                logEvent.AddPropertyIfAbsent(propertyFactory.CreateProperty(AppConstants.CORRELATION_ID, correlationId));
        }
    }
}
