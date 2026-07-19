@description('Azure region for all resources.')
param location string = resourceGroup().location

@description('Short alphanumeric prefix used to derive resource names.')
@minLength(3)
@maxLength(11)
param namePrefix string

@description('SKU for the Azure Container Registry.')
@allowed([
  'Basic'
  'Standard'
  'Premium'
])
param registrySku string = 'Standard'

var uniqueSuffix = uniqueString(resourceGroup().id)
var registryName = toLower('${namePrefix}acr${uniqueSuffix}')
var identityName = '${namePrefix}-api-mi'
var cosmosAccountName = toLower('${namePrefix}-cosmos-${uniqueSuffix}')
var databaseName = 'acrupload'
var containerName = 'deployments'

// Built-in role definition ids.
var acrPushRoleId = '8311e382-0749-4cb8-b61a-304f252e45ec'
var cosmosDataContributorRoleId = '00000000-0000-0000-0000-000000000002'

// Identity that the AcrUpload API runs as. It mints ACR push tokens and writes
// deployment records to Cosmos DB.
resource apiIdentity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: identityName
  location: location
}

resource registry 'Microsoft.ContainerRegistry/registries@2023-07-01' = {
  name: registryName
  location: location
  sku: {
    name: registrySku
  }
  properties: {
    adminUserEnabled: false
  }
}

// Grant the API identity AcrPush so it can issue scoped push tokens.
resource acrPushAssignment 'Microsoft.Authorization/roleAssignments@2022-04-01' = {
  name: guid(registry.id, apiIdentity.id, acrPushRoleId)
  scope: registry
  properties: {
    principalId: apiIdentity.properties.principalId
    principalType: 'ServicePrincipal'
    roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', acrPushRoleId)
  }
}

resource cosmosAccount 'Microsoft.DocumentDB/databaseAccounts@2024-11-15' = {
  name: cosmosAccountName
  location: location
  kind: 'GlobalDocumentDB'
  properties: {
    databaseAccountOfferType: 'Standard'
    disableLocalAuth: true
    consistencyPolicy: {
      defaultConsistencyLevel: 'Session'
    }
    locations: [
      {
        locationName: location
        failoverPriority: 0
      }
    ]
  }
}

resource database 'Microsoft.DocumentDB/databaseAccounts/sqlDatabases@2024-11-15' = {
  parent: cosmosAccount
  name: databaseName
  properties: {
    resource: {
      id: databaseName
    }
  }
}

resource container 'Microsoft.DocumentDB/databaseAccounts/sqlDatabases/containers@2024-11-15' = {
  parent: database
  name: containerName
  properties: {
    resource: {
      id: containerName
      partitionKey: {
        paths: [
          '/id'
        ]
        kind: 'Hash'
      }
    }
  }
}

// Grant the API identity data-plane write access to Cosmos DB.
resource cosmosDataAssignment 'Microsoft.DocumentDB/databaseAccounts/sqlRoleAssignments@2024-11-15' = {
  parent: cosmosAccount
  name: guid(cosmosAccount.id, apiIdentity.id, cosmosDataContributorRoleId)
  properties: {
    principalId: apiIdentity.properties.principalId
    roleDefinitionId: resourceId('Microsoft.DocumentDB/databaseAccounts/sqlRoleDefinitions', cosmosAccount.name, cosmosDataContributorRoleId)
    scope: cosmosAccount.id
  }
}

@description('Values needed to configure the AcrUpload API.')
type ProvisionedInfo = {
  @description('ACR login server, e.g. myregistry.azurecr.io.')
  acrLoginServer: string

  @description('Cosmos DB account endpoint.')
  cosmosAccountEndpoint: string

  @description('Cosmos SQL database name.')
  cosmosDatabaseName: string

  @description('Cosmos SQL container name.')
  cosmosContainerName: string

  @description('Resource id of the user-assigned identity the API should run as.')
  apiIdentityResourceId: string

  @description('Client id of the user-assigned identity.')
  apiIdentityClientId: string
}

output info ProvisionedInfo = {
  acrLoginServer: registry.properties.loginServer
  cosmosAccountEndpoint: cosmosAccount.properties.documentEndpoint
  cosmosDatabaseName: databaseName
  cosmosContainerName: containerName
  apiIdentityResourceId: apiIdentity.id
  apiIdentityClientId: apiIdentity.properties.clientId
}
