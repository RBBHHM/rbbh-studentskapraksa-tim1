using RBBH.ConnectedParties.API.Controllers.BaseController;
using RBBH.ConnectedParties.BL.ServiceInterfaces;
using RBBH.ConnectedParties.DL.DTO.LegalEntity;
using RBBH.ConnectedParties.DL.DTO.RelatedPersons;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RBBH.ConnectedParties.Helpers.Constants;
using RBBH.ConnectedParties.Exceptions;
using RBBH.ConnectedParties.Exceptions.Validations;
using RBBH.ConnectedParties.Helpers;
using RBBH.ConnectedParties.Localization;

namespace RBBH.ConnectedParties.API.Controllers;

/// <summary>
/// API za verifikaciju povezanih fizičkih i pravnih lica.
/// </summary>
[RBBH.ConnectedParties.Helpers.RequireActorEmail]
[ApiController]
[Route("api/verification")]
[Authorize]
[Produces("application/json")]
public class VerificationController : BaseResuItController
{
    private readonly IRelatedPersonService _relatedPersonService;
    private readonly ILegalEntityService _legalEntityService;

    public VerificationController(
        IRelatedPersonService relatedPersonService,
        ILegalEntityService legalEntityService)
    {
        _relatedPersonService = relatedPersonService;
        _legalEntityService = legalEntityService;
    }

    /// <summary>
    /// Verifikuje povezano fizičko lice.
    /// </summary>
    [HttpPost("physical-person/{id:long}")]
    [Authorize(Policy = ApplicationPolicies.PhysicalPersonsEdit)]
    [ProducesResponseType(typeof(RelatedPersonResponseDTO), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<RelatedPersonResponseDTO>> VerifyPhysicalPerson([FromRoute] long id)
    {
        var korisnik = CurrentUser();
        return await VerifyRecordAsync(() => _relatedPersonService.Verify(id, korisnik));
    }

    /// <summary>
    /// Verifikuje povezano pravno lice.
    /// </summary>
    [HttpPost("legal-person/{id:long}")]
    [Authorize(Policy = ApplicationPolicies.LegalPersonsEdit)]
    [ProducesResponseType(typeof(LegalEntityDTO), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<LegalEntityDTO>> VerifyLegalPerson([FromRoute] long id)
    {
        var korisnik = CurrentUser();
        return await VerifyRecordAsync(() => _legalEntityService.VerifyAsync(id, korisnik));
    }

    private async Task<ActionResult<T>> VerifyRecordAsync<T>(Func<Task<Result<T>>> verify)
    {
        try
        {
            return HandleResult(await verify());
        }
        catch (BusinessRuleException error) when (error.Code is RegistryVerification.SelfDenied or
            RegistryVerification.ProvenanceRequired or RegistryVerification.SharedRoleRequired)
        {
            var problem = new ProblemDetails
            {
                Status = error.Status,
                Detail = BackendMessages.Text(error.Code)
            };
            problem.Extensions["code"] = error.Code;
            return StatusCode(error.Status, problem);
        }
    }

    private string CurrentUser()
    {
        return RBBH.ConnectedParties.Helpers.AuthenticatedActor.Username(User);
    }
}
