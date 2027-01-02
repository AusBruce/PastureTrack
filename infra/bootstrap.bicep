// What is set up once, by a person, with their own login (scripts/azure-bootstrap.sh): the identity
// GitHub Actions signs in as, what it may do, and a budget alert. The deployment workflow cannot
// change any of it.
targetScope = 'resourceGroup'

param location string = resourceGroup().location

param identityName string = 'id-pasturetrack-github'

@description('The exact "sub" claim GitHub puts in the token for a job in the deployment environment.')
param federatedSubject string

@description('Who is told about spending. Without an address no budget is created.')
param budgetContactEmail string = ''

@description('Monthly amount in the billing currency of the subscription. An alert, never a cap.')
@minValue(1)
param budgetAmount int = 5

@description('The first day of a month, yyyy-MM-01. It cannot be changed once the budget exists.')
param budgetStartDate string = utcNow('yyyy-MM-01')

// Enough to deploy the two Container Apps resources in this resource group, and nothing else:
// no role assignments, no other resource type, no other resource group.
var roles = {
  containerAppsContributor: '358470bc-b998-42bd-ab17-a7e34c199c0f'
  managedEnvironmentsContributor: '57cc5028-e6a7-4284-868d-0611c5923f8d'
  reader: 'acdd72a7-3385-48ef-bd42-f606fba81ae7'
}

resource identity 'Microsoft.ManagedIdentity/userAssignedIdentities@2023-01-31' = {
  name: identityName
  location: location
  tags: {
    project: 'pasturetrack'
    purpose: 'github-deployment'
  }
}

resource federation 'Microsoft.ManagedIdentity/userAssignedIdentities/federatedIdentityCredentials@2023-01-31' = {
  parent: identity
  name: 'github-environment-demo'
  properties: {
    issuer: 'https://token.actions.githubusercontent.com'
    subject: federatedSubject
    audiences: [
      'api://AzureADTokenExchange'
    ]
  }
}

resource assignments 'Microsoft.Authorization/roleAssignments@2022-04-01' = [
  for role in items(roles): {
    name: guid(resourceGroup().id, identity.id, role.value)
    properties: {
      roleDefinitionId: subscriptionResourceId('Microsoft.Authorization/roleDefinitions', role.value)
      principalId: identity.properties.principalId
      principalType: 'ServicePrincipal'
    }
  }
]

resource budget 'Microsoft.Consumption/budgets@2023-11-01' = if (!empty(budgetContactEmail)) {
  name: 'budget-pasturetrack-demo'
  properties: {
    category: 'Cost'
    amount: budgetAmount
    timeGrain: 'Monthly'
    timePeriod: {
      startDate: budgetStartDate
    }
    notifications: {
      actualHalf: {
        enabled: true
        operator: 'GreaterThanOrEqualTo'
        threshold: 50
        thresholdType: 'Actual'
        contactEmails: [budgetContactEmail]
      }
      actualFull: {
        enabled: true
        operator: 'GreaterThanOrEqualTo'
        threshold: 100
        thresholdType: 'Actual'
        contactEmails: [budgetContactEmail]
      }
      forecastFull: {
        enabled: true
        operator: 'GreaterThanOrEqualTo'
        threshold: 100
        thresholdType: 'Forecasted'
        contactEmails: [budgetContactEmail]
      }
    }
  }
}

output clientId string = identity.properties.clientId
