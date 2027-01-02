// The public demonstration: one read-only container that scales to zero (ADR 0009).
// Deployed at resource-group scope by scripts/azure-deploy.sh. It creates nothing that has a
// fixed charge: no log workspace, no registry, no storage account, no dedicated profile.
targetScope = 'resourceGroup'

@description('Region of every resource.')
param location string = resourceGroup().location

param environmentName string = 'cae-pasturetrack-demo'

param appName string = 'ca-pasturetrack-demo'

@description('The image by digest, for example ghcr.io/owner/name@sha256:…, so that what runs is what was tested.')
param image string

@minValue(5)
@maxValue(600)
param simulatorIntervalSeconds int = 120

@description('Simulated readings older than this are removed, except the newest of each collar and animal.')
@minValue(1)
param telemetryRetentionHours int = 24

@description('A backstop: the simulator pauses while this many readings are stored.')
@minValue(1)
param maxStoredReadings int = 1000000

var tags = {
  project: 'pasturetrack'
  purpose: 'public-demo'
}

// The database is a file on the replica's own disk and is lost with the replica, on purpose.
var databasePath = '/data/pasturetrack.db'

resource environment 'Microsoft.App/managedEnvironments@2025-01-01' = {
  name: environmentName
  location: location
  tags: tags
  properties: {
    // No appLogsConfiguration, which means no log destination: log streaming still works, nothing is
    // stored and nothing is charged for storage. Azure refuses the documented value 'none'.
    workloadProfiles: [
      {
        name: 'Consumption'
        workloadProfileType: 'Consumption'
      }
    ]
    zoneRedundant: false
  }
}

var hostName = '${appName}.${environment.properties.defaultDomain}'

// Health probes come from the platform, not from the public host name.
var probeHeaders = [
  {
    name: 'Host'
    value: 'localhost'
  }
]

resource app 'Microsoft.App/containerApps@2025-01-01' = {
  name: appName
  location: location
  tags: tags
  properties: {
    environmentId: environment.id
    workloadProfileName: 'Consumption'
    configuration: {
      activeRevisionsMode: 'Single'
      maxInactiveRevisions: 5
      ingress: {
        external: true
        targetPort: 8080
        transport: 'auto'
        allowInsecure: false
        traffic: [
          {
            latestRevision: true
            weight: 100
          }
        ]
      }
    }
    template: {
      containers: [
        {
          name: 'pasturetrack'
          image: image
          resources: {
            cpu: json('0.5')
            memory: '1Gi'
          }
          // Nothing here can make the server writable: that needs Development (ADR 0008).
          env: [
            { name: 'ASPNETCORE_ENVIRONMENT', value: 'Production' }
            { name: 'AllowedHosts', value: '${hostName};localhost' }
            { name: 'Database__Path', value: databasePath }
            { name: 'Database__InitialiseDemo', value: 'true' }
            { name: 'Simulator__AutoStart', value: 'true' }
            { name: 'Simulator__IntervalSeconds', value: string(simulatorIntervalSeconds) }
            { name: 'Simulator__MaxStoredReadings', value: string(maxStoredReadings) }
            { name: 'Telemetry__RetentionHours', value: string(telemetryRetentionHours) }
          ]
          probes: [
            // The server listens only once the database is migrated and seeded: seconds at 0.5 vCPU,
            // and this allows more than a minute before the replica is restarted.
            {
              type: 'Startup'
              httpGet: { path: '/health/ready', port: 8080, httpHeaders: probeHeaders }
              initialDelaySeconds: 2
              periodSeconds: 8
              timeoutSeconds: 5
              failureThreshold: 10
            }
            {
              type: 'Liveness'
              httpGet: { path: '/health', port: 8080, httpHeaders: probeHeaders }
              periodSeconds: 30
              timeoutSeconds: 5
              failureThreshold: 3
            }
            {
              type: 'Readiness'
              httpGet: { path: '/health/ready', port: 8080, httpHeaders: probeHeaders }
              periodSeconds: 10
              timeoutSeconds: 5
              failureThreshold: 3
            }
          ]
        }
      ]
      // One replica at most: SQLite is a local file and SignalR has no backplane. None when nobody
      // is looking; an open page, with its live connection, keeps the one replica.
      scale: {
        minReplicas: 0
        maxReplicas: 1
        cooldownPeriod: 300
        rules: [
          {
            name: 'http'
            http: {
              metadata: {
                concurrentRequests: '10'
              }
            }
          }
        ]
      }
    }
  }
}

output url string = 'https://${app.properties.configuration.ingress.fqdn}'
output latestRevision string = app.properties.latestRevisionName
