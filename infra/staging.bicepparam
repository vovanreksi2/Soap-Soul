using 'main.bicep'

// Staging: its own resource group with the same services as production (deployed from the `dev` branch).
// Names carry the -stg suffix; the hash in them comes from the staging resource group id, so nothing collides.
param name = 'soapandsoul-stg'

// The subscription allows one free Linux plan and production uses it, so staging needs the cheapest paid one.
// The free SQL database is fine: the subscription may hold up to 10 free databases.
param appServicePlanSku = 'B1'
