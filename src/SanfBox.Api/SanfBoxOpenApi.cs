using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace SanfBox.Api;

/// <summary>
/// Two things the document would otherwise hide. Every <c>/api</c> route except the health probe answers 503
/// until the database, the master key and the owner email are set, because a middleware refuses them before
/// any endpoint runs, and a document built from endpoint metadata cannot see that. And a signed-in caller is a
/// cookie: the sign-in route sets it, the browser sends it back, and the operations that need one say so
/// instead of looking open.
/// </summary>
internal sealed class SanfBoxOpenApi : IOperationFilter
{
    private const string Refusal =
        "مفيش حسابات متظبطة، فالـ API مش بيشتغل. ظبّط التلاتة دول قبل ما تبدأ:\nConnectionStrings:SanfBox\nSecurity:MasterKey\nAccounts:OwnerEmail";

    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        var path = "/" + (context.ApiDescription.RelativePath ?? string.Empty).TrimStart('/');
        if (!path.StartsWith("/api", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        operation.Responses ??= new OpenApiResponses();

        // The health probe is the one route the refusal lets through, so it is the one that does not get it.
        if (!path.StartsWith("/api/health", StringComparison.OrdinalIgnoreCase))
        {
            operation.Responses["503"] = new OpenApiResponse
            {
                Description = "No database, master key or owner email is set, so the API refuses every route but /api/health.",
                Content = new Dictionary<string, OpenApiMediaType>
                {
                    ["application/json"] = new OpenApiMediaType
                    {
                        Example = new JsonObject { ["error"] = Refusal },
                    },
                },
            };
        }

        var needsSignIn = context.ApiDescription.ActionDescriptor.EndpointMetadata.OfType<IAuthorizeData>().Any();
        if (!needsSignIn)
        {
            return;
        }

        operation.Responses["401"] = new OpenApiResponse
        {
            Description = "Not signed in: the sanfbox cookie is absent or has expired.",
        };
        operation.Security =
        [
            new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference("cookie", context.Document, null)] = [],
            },
        ];
    }
}
