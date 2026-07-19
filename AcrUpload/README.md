# AcrUpload

A proof-of-concept web API that backs a `bicep deploy` workflow with an Azure
Container Registry (ACR) and Cosmos DB. The server owns the registry and a
managed identity, hands out short-lived scoped push tokens, and records
(simulated) deployments.

## Flow

```mermaid
sequenceDiagram
    participant CLI as bicep deploy
    participant API as AcrUpload API
    participant ACR as Azure Container Registry
    participant DB as Cosmos DB

    CLI->>API: POST /registry/upload-token { repository }
    API->>ACR: OAuth2 exchange (managed identity)
    ACR-->>API: scoped push token
    API-->>CLI: { loginServer, repository, accessToken }
    CLI->>ACR: AcrPush artifact (bearer = accessToken)
    CLI->>API: POST /deploy { artifactReference }
    API->>DB: save deployment record
    API-->>CLI: { deploymentId, status }
```

1. The CLI requests an upload token. The API uses its **managed identity** to
   perform the ACR OAuth2 token exchange (`/oauth2/exchange` →
   `/oauth2/token`) and returns a token scoped to `pull,push` on a specific
   repository.
2. The CLI pushes (AcrPush) the artifact directly to the registry using that
   token as a bearer credential.
3. The CLI calls `/deploy` with the resulting artifact reference. The API
   simulates a deployment and persists a record to Cosmos DB.

## Endpoints

| Method | Route                     | Description                                             |
| ------ | ------------------------- | ------------------------------------------------------- |
| GET    | `/`                       | Health check.                                           |
| POST   | `/registry/upload-token`  | Issue a scoped ACR push token ("upload link").          |
| POST   | `/deploy`                 | Simulate a deployment and persist it to Cosmos DB.      |
| GET    | `/deploy/{id}`            | Fetch a previously recorded deployment.                 |

### Examples

```bash
# Request an upload token
curl -X POST http://localhost:5080/registry/upload-token \
  -H "Content-Type: application/json" \
  -d '{ "repository": "my-module" }'

# Record a (simulated) deployment
curl -X POST http://localhost:5080/deploy \
  -H "Content-Type: application/json" \
  -d '{ "artifactReference": "myregistry.azurecr.io/bicep/modules/my-module:v1", "name": "demo" }'
```

## Provisioning (Bicep)

`infra/main.bicep` provisions:

- an Azure Container Registry,
- a user-assigned managed identity the API runs as,
- an **AcrPush** role assignment on the registry for that identity,
- a Cosmos DB (SQL) account, database, and container, and
- a **Cosmos DB Built-in Data Contributor** role assignment for that identity.

The `info` output supplies the values the API needs (`Acr:LoginServer`,
`Cosmos:AccountEndpoint`, etc.).

```bash
az deployment group create \
  --resource-group <rg> \
  --template-file infra/main.bicep \
  --parameters infra/main.bicepparam
```

## Configuration

Set these via `appsettings.json`, environment variables, or user secrets:

| Setting                 | Description                                   |
| ----------------------- | --------------------------------------------- |
| `Acr:LoginServer`       | ACR login server, e.g. `myregistry.azurecr.io`. |
| `Acr:RepositoryPrefix`  | Repository namespace prefix for tokens.       |
| `Cosmos:AccountEndpoint`| Cosmos DB account endpoint.                   |
| `Cosmos:DatabaseName`   | Cosmos SQL database (default `acrupload`).    |
| `Cosmos:ContainerName`  | Cosmos SQL container (default `deployments`). |

Authentication uses `DefaultAzureCredential`, so locally the API uses your
developer credentials (Azure CLI / VS) and in Azure it uses the assigned
managed identity.

## Run

```bash
dotnet run --project src/AcrUpload.Api
# OpenAPI document (Development): http://localhost:5080/openapi/v1.json
```
