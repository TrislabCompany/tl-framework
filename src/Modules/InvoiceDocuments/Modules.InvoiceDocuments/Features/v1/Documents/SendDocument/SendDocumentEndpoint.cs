using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Trislab.Framework.Shared.Identity.Authorization;
using Trislab.Modules.InvoiceDocuments.Contracts.Authorization;
using Trislab.Modules.InvoiceDocuments.Contracts.v1.Documents;

namespace Trislab.Modules.InvoiceDocuments.Features.v1.Documents.SendDocument;

public static class SendDocumentEndpoint
{
    internal static RouteHandlerBuilder MapSendDocumentEndpoint(this IEndpointRouteBuilder endpoints)
    {
        return endpoints.MapPost("/documents/{documentId:guid}/send",
                async (Guid documentId, SendDocumentCommand body, IMediator mediator, CancellationToken ct) =>
                {
                    ArgumentNullException.ThrowIfNull(body);
                    return TypedResults.Ok(await mediator.Send(body with { DocumentId = documentId }, ct));
                })
            .WithName("SendInvoiceDocument")
            .WithSummary("E-mail an issued document to the customer, with its PDF")
            .RequirePermission(InvoiceDocumentsPermissions.Documents.Send);
    }
}
