using AcrUpload.Api.Endpoints;
using AcrUpload.Api.Options;
using AcrUpload.Api.Services;
using Azure.Core;
using Azure.Identity;
using Microsoft.Azure.Cosmos;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();

builder.Services.AddOptions<AcrOptions>()
    .Bind(builder.Configuration.GetSection(AcrOptions.SectionName));
builder.Services.AddOptions<CosmosOptions>()
    .Bind(builder.Configuration.GetSection(CosmosOptions.SectionName));

// A single credential (managed identity in Azure, developer credentials locally)
// is used both to mint ACR tokens and to authenticate to Cosmos DB.
builder.Services.AddSingleton<TokenCredential>(_ => new DefaultAzureCredential());

builder.Services.AddHttpClient<IAcrTokenService, AcrTokenService>();
builder.Services.AddHttpClient<IAcrContentReader, AcrContentReader>();

builder.Services.AddSingleton(sp =>
{
    var options = sp.GetRequiredService<IOptions<CosmosOptions>>().Value;
    var clientOptions = new CosmosClientOptions
    {
        SerializerOptions = new CosmosSerializationOptions
        {
            PropertyNamingPolicy = CosmosPropertyNamingPolicy.CamelCase,
        },
    };

    if (options.UsesAccountKey)
    {
        // The local Cosmos DB emulator uses a well-known account key and a self-signed
        // certificate, so accept its certificate and connect via the gateway.
        clientOptions.ConnectionMode = ConnectionMode.Gateway;
        clientOptions.LimitToEndpoint = true;
        clientOptions.HttpClientFactory = () => new HttpClient(new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback =
                HttpClientHandler.DangerousAcceptAnyServerCertificateValidator,
        });

        return new CosmosClient(options.AccountEndpoint, options.AccountKey, clientOptions);
    }

    var credential = sp.GetRequiredService<TokenCredential>();
    return new CosmosClient(options.AccountEndpoint, credential, clientOptions);
});

builder.Services.AddSingleton<IDeploymentStore, CosmosDeploymentStore>();
builder.Services.AddHostedService<CosmosInitializer>();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapGet("/", () => Results.Ok(new { service = "AcrUpload", status = "ok" }));

app.MapRegistryEndpoints();
app.MapDeploymentEndpoints();

app.Run();
