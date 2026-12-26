# Deploying to Azure

Production runs on one Azure App Service instance with a SQLite file on its `/home` share, and Blob Storage for photos.
Everything is described in
[`infra/main.bicep`](../../infra/main.bicep) and deployed by
[`.github/workflows/deploy.yml`](../../.github/workflows/deploy.yml):

- every push and pull request: restore → build → test → validate Bicep → publish;
- push to `main` (or a manual run on `main`), in the `production` environment:
  1. deploy `infra/main.bicep` to the resource group (idempotent; unchanged resources are left alone);
  2. stop the Web App, so that no old container holds the database file;
  3. deploy the app to the Web App from the template outputs;
  4. start the Web App (also when step 2 or 3 failed);
  5. poll `/healthz` until it answers.

GitHub signs in to Azure with OpenID Connect. The app signs in to Blob Storage and Key Vault with a managed
identity. No passwords, connection secrets or storage keys exist anywhere. The only secrets are third-party API keys
(Anthropic, the MCP key); they live in Key Vault and are set by hand, never by the template or the pipeline.

## What gets deployed

| Resource | Name | Notes |
|---|---|---|
| User-assigned managed identity | `id-soapandsoul` | The app's identity for Blob Storage and Key Vault |
| Storage account + `images` container | `stsoapandsoul<hash>` | No public access, shared keys disabled, 7-day soft delete |
| App Service plan | `asp-soapandsoul` | Linux F1 (free); skipped when an existing plan is reused |
| Web App | `app-soapandsoul-<hash>` | .NET 10, HTTPS only; the database is `/home/data/soap.db`; Always On and health check `/healthz` only on B1 and higher |
| Key Vault | `kvsoapandsoul<hash>` | RBAC only; the app identity has *Key Vault Secrets User* |

`<hash>` is derived from the resource group id, so names are stable across deployments. The names and SKUs
are parameters in `main.bicep`; set them in [`infra/main.bicepparam`](../../infra/main.bicepparam).
The resource group also holds the old Azure SQL server, which the template no longer describes and never deletes
([The old Azure SQL database](#the-old-azure-sql-database)).

### How the app uses them

The template writes these app settings; nothing is configured by hand:

| Setting | Value |
|---|---|
| `ConnectionStrings__Sqlite` | `Data Source=/home/data/soap.db;Vfs=unix-dotfile` |
| `Images__Provider` | `AzureBlob` |
| `Images__BlobServiceUri` / `Images__Container` | the storage account's blob endpoint / `images` |
| `Images__ManagedIdentityClientId` | the identity's client id |
| `KeyVault__Uri` / `KeyVault__ManagedIdentityClientId` | the vault's URI / the identity's client id |
| `Llm__Provider` | `Anthropic` |

- **Database**: the app creates the file and its folder, and applies the migrations (`src/SoapAndSoul.Data/Migrations`) at
  startup. Details and risks: [The SQLite file](#the-sqlite-file).
- **Photos**: uploaded to the private `images` container. The app streams them to the browser at
  `/images/{name}`, so photo URLs stay the same as in development and the storage account stays private.
  The identity has *Storage Blob Data Contributor* on the `images` container only.
- **Secrets**: at startup the app loads the vault's secrets into configuration (`--` stands for `:`):

  | Secret | Setting | Without it |
  |---|---|---|
  | `Llm--ApiKey` | `Llm:ApiKey` | voice drafts are off (the microphone button is hidden) |
  | `Mcp--ApiKey` | `Mcp:ApiKey` | `/mcp` is off (404); with it, clients send `Authorization: Bearer <key>` |

  Secrets are read once, so the app is restarted after a change (`infra/set-secrets.sh` does it).

## The SQLite file

`/home` is App Service's persistent storage: it survives deployments and restarts, and everything else in the container
does not. The database is outside `/home/site/wwwroot`, so a deployment never touches it and the app never serves it.
Never commit the file or upload it as a workflow artifact.

**The risk: `/home` is a network share.** Microsoft's App Service on Linux FAQ advises against SQLite there because file
locks may not work, and there are reports of a failing `COMMIT` on such a share even without WAL. This setup avoids the
two things that are known to break, but it was not tested on App Service before the first deployment:

- **No WAL** (`journal_mode=DELETE`): WAL needs shared memory, which a network share does not have. EF Core turns WAL on
  when it creates a SQLite file, so the app creates the file itself, sets the mode at every start, and refuses to start
  if SQLite answers anything but `delete`.
- **`Vfs=unix-dotfile`**: the lock is a folder, `/home/data/soap.db.lock`, instead of a POSIX file lock. Every access,
  reads included, takes turns; a request waits up to 30 seconds for its turn, asking every 150 ms (three parallel
  «Комора» queries took about 0.3 s instead of 0.02 s on a local disk; `/home` was not measured). The VFS does not exist on Windows, so
  `appsettings.json` (development) does not use it.

**One instance only.** Never scale the app out, and do not open the file from another program while the app runs. F1
cannot scale out; on B1 and higher keep the instance count at 1 and autoscale off. This is also why a deployment stops
the app first. App Service can still overlap two containers when it moves or restarts the app by itself; the lock
folder covers that while both run; if the old one is killed while it holds the lock, see [Recovery](#recovery).

After the first deployment, a green `/healthz` shows only that the app started, so the file was created and written; it
does not touch the database and says nothing about later locking. Check the startup log for
errors, save a recipe, reload it, restart the app and check that the recipe is still there.

**If the first deployment with SQLite fails, enter nothing until one is green.** The template step has already replaced the
app settings, so the previous package, started again by the workflow, runs on a throwaway SQLite file under
`/home/site/wwwroot` that the new version never reads. Stop the app. If the failure was the package step on a stopped app,
remove the *Stop app* and *Start app* steps from `deploy.yml` and deploy again.

### Recovery

If the app does not start, read the log first ([Operations](#operations)). The commands to reach the file are in
[Copying the file](#copying-the-file).

| Log | Cause | What to do |
|---|---|---|
| `database is locked` at startup | The app was killed while it held `soap.db.lock` | Nothing for the first 3 minutes: a start removes a lock older than that («Removed the stale database lock»). To go faster, stop the app, delete the folder `/home/data/soap.db.lock`, start it |
| Requests answer 500 after about 30 s with `database is locked`, while `/healthz` stays green | A container was killed while it held `soap.db.lock` and the running one had already started: the lock is removed only at a start | Stop the app, delete the folder `/home/data/soap.db.lock`, start it (a restart at least 3 minutes after the lock was made also removes it) |
| `Migrations did not finish in 120 s` | A killed migration left its row in `__EFMigrationsLock`, which EF waits on forever | Stop the app, run `DROP TABLE "__EFMigrationsLock";` on the file, start it. On the very first start, when there is no data yet, delete `soap.db` instead |
| `unable to open database file` | The file is in WAL mode (for example an uploaded development copy), which `unix-dotfile` cannot open | Run `PRAGMA journal_mode=DELETE;` on the file on your computer and upload it again |

Never delete `soap.db-journal` on its own: after a crash SQLite needs it to undo the unfinished write.

### Copying the file

Stop the app first, so the copy is consistent. The deployment site (Kudu) accepts your Azure sign-in; its basic-auth
credentials stay off. These commands have not been tried on this app yet:

```bash
APP=$(az webapp list -g $RG --query "[?starts_with(name, 'app-soapandsoul')].name | [0]" -o tsv)
FILES=https://$APP.scm.azurewebsites.net/api/vfs/data
TOKEN=$(az account get-access-token --query accessToken -o tsv)

az webapp stop -g $RG -n $APP
curl -fsS -H "Authorization: Bearer $TOKEN" $FILES/                                                   # list
curl -fsS -H "Authorization: Bearer $TOKEN" $FILES/soap.db -o soap.db                                 # download
curl -fsS -H "Authorization: Bearer $TOKEN" -H "If-Match: *" -T soap.db $FILES/soap.db                # upload
curl -fsS -H "Authorization: Bearer $TOKEN" $FILES/soap.db | cmp - soap.db && az webapp start -g $RG -n $APP   # read back, then start
```

An upload overwrites the file in place, so a broken connection leaves a broken database: read the file back and start the app
only when it is identical (after a download alone, just start it).

If the list shows `soap.db-journal` after the stop, download it together with the file: the two belong together.
Check a copy with `sqlite3 soap.db "PRAGMA quick_check;"`.

### Backups (proposal, not built yet)

**There is no automatic backup of the database yet**; until there is, copy the file by hand as above. The plan is a
separate pull request (the import of the old data does not wait for it, the owner's decision in #111: the import script makes its own copies):

- A hosted service in the app copies the database with SQLite's online backup API (`SqliteConnection.BackupDatabase`) to
  the container's local temp folder, checks the copy with `PRAGMA quick_check`, and uploads it to a new private `backups`
  container of the existing storage account. A plain file copy of a running database could be torn; this one is not.
- It uses the app's existing managed identity, with *Storage Blob Data Contributor* on that container too, so there is
  no new secret.
- It runs at startup if the last copy is older than 24 hours, then daily. F1 unloads an idle app, so a timer alone would
  often miss its hour; on a day nobody opens the app there is nothing new to copy.
- A lifecycle rule deletes copies after 30 days.

To restore: stop the app, download the chosen copy, run `PRAGMA quick_check` on it, upload it as `/home/data/soap.db`,
delete `soap.db-journal` and `soap.db.lock` if they are there (they belong to the replaced file), start the app.

### Free App Service plan (F1)

The plan defaults to F1 (`appServicePlanSku`), which costs nothing but:

- **Cold starts**: without Always On the app is unloaded after about 20 idle minutes. The next visit starts it again
  (a few seconds).
- **60 CPU minutes a day**: when they are used up the app is stopped until the quota resets. A single user stays well
  below it; voice drafts and photo uploads cost the most.
- **No custom domains**: the app is only reachable at `<name>.azurewebsites.net`.
- **One free Linux plan per subscription**: deployment fails with *Exceeded the limit of 1 free tier linux server
  farm* if another one exists.

Set `appServicePlanSku` to `B1` in `infra/main.bicepparam` to get Always On, the health check and custom domains back.
Moving an existing B1 plan to F1 can fail while the site still has Always On; turn it off first and re-run the workflow:
`az webapp config set -g $RG -n <app> --always-on false`.

## One-time setup

Run with the [Azure CLI](https://learn.microsoft.com/cli/azure/install-azure-cli) after `az login`.
You need Owner (or User Access Administrator) on the resource group to grant the roles below.
The commands are bash. In Git Bash on Windows, run `export MSYS_NO_PATHCONV=1` first, otherwise arguments
such as `/subscriptions/...` are rewritten into Windows paths.

```bash
RG=<resource-group>            # the old site's resource group, or a new one
LOCATION=westeurope            # only used if the group is new
REPO=vovanreksi2/Soap-Soul

az group create -n $RG -l $LOCATION        # skip if it exists
RG_ID=$(az group show -n $RG --query id -o tsv)
```

### 1. Deployment identity for GitHub Actions

```bash
CLIENT_ID=$(az ad app create --display-name "soapandsoul-github-deploy" --query appId -o tsv)
az ad sp create --id $CLIENT_ID
az ad app federated-credential create --id $CLIENT_ID --parameters "{
  \"name\": \"github-production\",
  \"issuer\": \"https://token.actions.githubusercontent.com\",
  \"subject\": \"repo:$REPO:environment:production\",
  \"audiences\": [\"api://AzureADTokenExchange\"]
}"

# GitHub may send the subject in its ID-based form instead
# (repo:<owner>@<owner-id>/<repo>@<repo-id>:environment:production), so trust that one too.
# Needs the GitHub CLI (gh auth login).
OWNER_ID=$(gh api repos/$REPO --jq .owner.id)
REPO_ID=$(gh api repos/$REPO --jq .id)
az ad app federated-credential create --id $CLIENT_ID --parameters "{
  \"name\": \"github-production-ids\",
  \"issuer\": \"https://token.actions.githubusercontent.com\",
  \"subject\": \"repo:${REPO%%/*}@$OWNER_ID/${REPO#*/}@$REPO_ID:environment:production\",
  \"audiences\": [\"api://AzureADTokenExchange\"]
}"

# Create and update resources in the group.
az role assignment create --assignee $CLIENT_ID --role Contributor --scope $RG_ID

# Assign roles, but only the two the template grants the app identity:
# "Storage Blob Data Contributor" and "Key Vault Secrets User".
BLOB_ROLE=ba92f5b4-2d11-453d-a403-e96b0029c9fe
KV_ROLE=4633458b-17de-408a-b874-0445c86b69e6
az role assignment create --assignee $CLIENT_ID --role "Role Based Access Control Administrator" --scope $RG_ID \
  --condition-version 2.0 --condition "((!(ActionMatches{'Microsoft.Authorization/roleAssignments/write'})) OR (@Request[Microsoft.Authorization/roleAssignments:RoleDefinitionId] ForAnyOfAnyValues:GuidEquals {$BLOB_ROLE, $KV_ROLE})) AND ((!(ActionMatches{'Microsoft.Authorization/roleAssignments/delete'})) OR (@Resource[Microsoft.Authorization/roleAssignments:RoleDefinitionId] ForAnyOfAnyValues:GuidEquals {$BLOB_ROLE, $KV_ROLE}))"

echo "AZURE_CLIENT_ID=$CLIENT_ID"
echo "AZURE_TENANT_ID=$(az account show --query tenantId -o tsv)"
echo "AZURE_SUBSCRIPTION_ID=$(az account show --query id -o tsv)"
echo "AZURE_RESOURCE_GROUP=$RG"
```

The federated credential only works for jobs in the `production` environment of this repository.

If the login step still fails with `AADSTS700213: No matching federated identity record found for presented assertion
subject '...'` (for example, after the repository was renamed or transferred), add another federated credential
whose `subject` is exactly the value quoted in the error.

If the deployment identity already has this role with the older, Blob-only condition, delete that assignment
(`az role assignment delete --assignee $CLIENT_ID --role "Role Based Access Control Administrator" --scope $RG_ID`)
and create it again with the command above.

### 2. GitHub repository

1. **Settings → Environments → New environment** `production`. Optionally add required reviewers and limit
   deployment branches to `main`.
2. **Settings → Secrets and variables → Actions → Variables**: add the four values printed above.
   They are identifiers, not secrets.
3. Push to `main` or run **Actions → Build and deploy → Run workflow**. The first run creates everything;
   later runs only update what changed.

### 3. Secrets

After the first deployment has created the vault, put the keys into it:

```bash
bash infra/set-secrets.sh $RG     # asks for the Anthropic API key (or reads ANTHROPIC_API_KEY), generates the MCP key
```

The script grants you *Key Vault Secrets Officer* on the vault, writes `Llm--ApiKey` and a random `Mcp--ApiKey`
(existing ones are kept), and restarts the app. Later: `--anthropic` replaces the Anthropic key, `--rotate-mcp`
issues a new MCP key. Read the MCP key for a client with
`az keyvault secret show --vault-name <vault> -n Mcp--ApiKey --query value -o tsv`, then:

```bash
claude mcp add --transport http soap-and-soul https://<app>.azurewebsites.net/mcp --header "Authorization: Bearer <key>"
```

### 4. Reusing the old site

- **Resource group**: use it as `AZURE_RESOURCE_GROUP`. The template only adds its own resources and leaves
  the others alone (deployments are incremental).
- **App Service plan**: set `appServicePlanId` in `infra/main.bicepparam` to the old plan's resource id
  (`az appservice plan show -g $RG -n <plan> --query id -o tsv`). The plan must be **Linux** and in the same
  region. A Windows plan cannot host this template's Linux app; leave the parameter empty to get a new plan.
- **Web App name**: set `webAppName` if you want a specific `<name>.azurewebsites.net`. To reuse the old Web App
  itself, it must be a Linux app; its settings are replaced by the template's.
- **Custom domain** (needs B1 or higher): point a `CNAME` at the new Web App (plus the `asuid` TXT record App Service asks for), then:

  ```bash
  APP=$(az webapp list -g $RG --query "[?starts_with(name, 'app-soapandsoul')].name | [0]" -o tsv)
  DOMAIN=<app.example.com>
  az webapp config hostname add -g $RG --webapp-name $APP --hostname $DOMAIN
  az webapp config ssl create -g $RG -n $APP --hostname $DOMAIN          # free managed certificate
  az webapp config ssl bind -g $RG -n $APP --ssl-type SNI \
    --certificate-thumbprint $(az webapp config ssl list -g $RG \
      --query "[?subjectName=='$DOMAIN'].thumbprint | [0]" -o tsv)
  ```

## Operations

- **Logs**: `az webapp log tail -g $RG -n $APP` (enable with `az webapp log config -g $RG -n $APP --docker-container-logging filesystem`).
- **Backups**: the database has no automatic backup yet ([proposal](#backups-proposal-not-built-yet)); deleted blobs are kept for 7 days.
- **Rollback**: re-run the deploy job of an earlier successful workflow run. Migrations are not rolled back.
  **Never re-run a run from before the move to SQLite (#107)**: it deploys the old template and code, which put the app
  back on the old Azure SQL database. To undo a later change, revert it in git instead.
- **Querying the database yourself**: download a copy ([Copying the file](#copying-the-file)) and open that.

## The old Azure SQL database

Until December 2026 production used Azure SQL (`sql-soapandsoul-<hash>` / `soapandsoul-db`, the free offer). It used up
its monthly free allowance and paused, so the app moved to SQLite with an empty database. Since 24 December it is active again.
**The old database holds the only copy of the data from before the move. Do not delete it, its server or the resource
group.** Deployments are incremental, so dropping it from the template leaves it in place.

- Protect it from an accidental delete (by hand, once; needs Owner or User Access Administrator):

  ```bash
  SQL=$(az sql server list -g $RG --query "[0].name" -o tsv)
  az lock create --name keep-old-database --lock-type CanNotDelete -g $RG \
    --resource-type Microsoft.Sql/servers --resource-name $SQL
  ```

- The server is still reachable from Azure services (its `0.0.0.0` firewall rule), with Entra sign-in only, and its only
  admin is the app identity `id-soapandsoul` (after the import: the owner). The template no longer manages any of it. It goes away after the import,
  when the owner says so.
- An older Basic-tier database, `soapandsoul`, may still be on the same server: `az sql db list -g $RG -s $SQL -o table`.
- The last commit with the SQL Server code and migrations is `f144ffe`.

### Bringing the data over

A one-off script (#111), run by the owner on their own computer, brings the data of `soapandsoul-db` into `/home/data/soap.db`.
The source is that database and not the older Basic one, `soapandsoul`, which holds nothing after 6 October. The script never
ran against Azure before the owner's first run; it was rehearsed with stand-ins for `az`, the deployment site and Azure SQL.

What it does with the data:

- **What was entered since the move stays.** Recipes and ingredients that exist only in the current database are not touched;
  one that is in both stays as it is now and is listed in the report with its old values. Batches made before the move are
  added to it.
- **The supplier catalog is not doubled**: its entries have the same ids in both databases. An entry nobody touched since the
  move takes its old state, sizes and prices.
- Everything else comes over with its ids, dates and deleted rows (so old links keep working). The hourly rate
  comes over unless it was changed since. Photos are in Blob Storage and need nothing.
- Running it again adds only what is missing, and never brings back what was changed or deleted after the import.

**Before you start** (bash; on Windows use Git Bash):

- the [Azure CLI](https://learn.microsoft.com/cli/azure/install-azure-cli), signed in with `az login` as an Owner or
  Contributor of the resource group; the [.NET 10 SDK](https://dotnet.microsoft.com/download); `curl`;
- a checkout of the commit that production runs (the script stops if the migrations differ);
- no VPN that sends the database traffic through another address than web traffic (or give that address with `--ip`).

**1. Dry run.** It writes nothing to the app, which keeps running:

```bash
bash tools/import-azure-sql.sh <resource-group>
```

The first run changes two things on the old SQL server, because only its one administrator can sign in, and only from an
allowed address:

- you become its administrator instead of the app identity `id-soapandsoul`, **and stay it** (the owner's decision; the app no
  longer uses this server). To put the identity back, see step 5;
- a firewall rule `import-temp` for your address exists while the data is read (the address comes from `api.ipify.org`) and is
  removed at the end. If the server has a delete lock, the rule cannot be deleted: the script closes it instead
  (`0.0.0.0`, the same as the rule for Azure services that is already there).

It then copies the old database into `tools/.import/old.db`. Later runs use that copy and do not touch Azure SQL;
`--new-snapshot` reads it again. `old.db` is also a second copy of your data: keep it.

**2. Read the report**, `tools/.import/report-<time>.txt` (the script prints its path):

| Section | What to look at |
|---|---|
| KEPT | Rows you entered or changed since the move, with the old values that were not imported. `CHECK the recipe …` marks an old recipe whose amount was in another unit, or whose ingredient is deleted on one side: correct it in the app after the import |
| THE SAME NAME TWICE | The same thing entered again by hand. Both stay; delete the one you do not need in the app |
| RECIPES ADDED, INGREDIENTS ADDED | Is everything you remember there? |
| CATALOG ENTRIES THAT GET BACK WHAT YOU SET | The supplier entries that are in stock or to order again |

**3. Import.** It shows the dry run once more and starts only after you type `IMPORT`. The app is stopped for a few minutes: do not
use it, and do not push to `main` meanwhile, because a deployment starts the app.

```bash
bash tools/import-azure-sql.sh <resource-group> --apply
```

The script stops the app, waits until nobody holds the file, takes a fresh copy and merges into it. It keeps the database from
before the import twice, as `soap-before-import-<time>.db` in `tools/.import` and in `/home/data`, then writes the new file,
reads it back, compares the two and starts the app. If anything fails, it starts the app on the untouched database or puts the
original back; if even that fails, it leaves the app stopped and prints the commands that put the original back.

**4. Check.** Reload the app on every device. Look at a few recipes with their batches and photos, at «Комора» and at the hourly rate, then run
«Ціни з сайтів»: the catalog came back with its old prices.

To undo the import, paste the commands the script printed at the end. They put `soap-before-import-<time>.db` back; anything
entered after the import is lost.

**5. Later.** To make the app identity the SQL administrator again (the command with its values is also in
`tools/.import/restore-sql-admin.txt`; the id is the identity's *client* id):

```bash
SQL=$(az sql server list -g $RG --query "[?starts_with(name, 'sql-soapandsoul')].name | [0]" -o tsv)
az sql server ad-admin create -g $RG -s $SQL --display-name id-soapandsoul \
  --object-id $(az identity show -g $RG -n id-soapandsoul --query clientId -o tsv)
```

`tools/.import` holds your data and is ignored by git. Do not publish it.

| Message | What to do |
|---|---|
| `The free allowance of soapandsoul-db is used up` | Nothing was read. Wait for the first day of the next month |
| `The firewall rule is not in effect yet … Client with IP address 'x' is not allowed` for minutes | Azure sees another address: run again with `--ip x` |
| `SQL error 0` or a timeout | Your network blocks outgoing port 1433: use another one |
| `The migrations of the old database are not the first ones of this checkout`, `The columns … differ` | Not the expected database. Nothing was written; report it in #111 |
| `… has other migrations than this checkout` | Check out the commit that production runs |
| `The database is still in use` | The app was started again. Try later, or see [Recovery](#recovery) for a lock that was left behind |

## Changing the data model

After changing the model, add a migration; the app applies it at the next start:

```bash
dotnet ef migrations add <Name> --project src/SoapAndSoul.Data
```

`MigrationTests` fails if the migrations are behind the model.
