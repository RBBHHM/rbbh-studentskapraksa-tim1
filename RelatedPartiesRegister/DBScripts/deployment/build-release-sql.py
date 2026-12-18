"""Offline SQL generation only; no database connection or execution."""
from pathlib import Path
import argparse
import os
import re
import shutil
import subprocess

here = Path(__file__).resolve().parent
project = here.parents[1]
parser = argparse.ArgumentParser()
parser.add_argument("output", type=Path)
args = parser.parse_args()
out = args.output.resolve()
out.mkdir(parents=True, exist_ok=True)

def write(name, value):
    (out / name).write_text(value, encoding="utf-8-sig")

def read(path):
    return path.read_text(encoding="utf-8-sig")

def constants(file):
    return dict(re.findall(r'public const string (\w+)\s*=\s*"([^"]+)";', read(project / "Helpers/Constants" / file)))

def literal(value):
    return "N'" + value.replace("'", "''") + "'"

def values(rows):
    return ",\n".join("(" + ",".join(map(literal, row)) + ")" for row in rows)

roles = constants("ApplicationAccessRoles.cs")
permissions = constants("ApplicationPermissions.cs")
matrix = read(project / "Helpers/Constants/RolePermissionMatrix.cs")
grants = []
for role, expression in re.findall(r'\[ApplicationAccessRoles\.(\w+)\]\s*=\s*(\[[^\]]*\]|ApplicationPermissions\.All)', matrix, re.S):
    names = list(permissions) if expression.endswith(".All") else re.findall(r'ApplicationPermissions\.(\w+)', expression)
    grants.extend((roles[role], permissions[name]) for name in names)
if not grants or len({p for r,p in grants if r == roles["Administrator"]}) != len(permissions):
    raise RuntimeError("Role matrix could not be parsed; inspect the source.")
seed = f"""SET NOCOUNT ON;
SET XACT_ABORT ON;
IF DB_NAME()<>N'RelatedPartiesRegDB' OR @@TRANCOUNT<>0 THROW 51510,'Wrong database or transaction.',1;
IF EXISTS(SELECT 1 FROM dbo.APP_USERS) THROW 51511,'PROD bootstrap must precede user provisioning.',1;
BEGIN TRY
BEGIN TRAN;
DECLARE @roles table(NAME nvarchar(100) PRIMARY KEY);
INSERT @roles VALUES {values([(r,) for r in roles.values()])};
INSERT dbo.ROLES(ID,IS_ACTIVE,NAME,CREATED_BY,CREATED_AT)
SELECT NEXT VALUE FOR dbo.RolesIdSequence,1,r.NAME,N'migration',SYSUTCDATETIME()
FROM @roles r WHERE NOT EXISTS(SELECT 1 FROM dbo.ROLES x WHERE x.NAME=r.NAME);
DECLARE @permissions table(CODE nvarchar(100) PRIMARY KEY,MODULE nvarchar(50));
INSERT @permissions VALUES {values([(p,p.rsplit('_',1)[0]) for p in permissions.values()])};
INSERT dbo.PERMISSIONS(ID,IS_ACTIVE,MODULE,CODE)
SELECT NEXT VALUE FOR dbo.PermissionsIdSequence,1,p.MODULE,p.CODE
FROM @permissions p WHERE NOT EXISTS(SELECT 1 FROM dbo.PERMISSIONS x WHERE x.CODE=p.CODE);
DECLARE @grants table(ROLE_NAME nvarchar(100),CODE nvarchar(100),PRIMARY KEY(ROLE_NAME,CODE));
INSERT @grants VALUES {values(grants)};
INSERT dbo.ROLE_PERMISSIONS(ROLE_ID,PERMISSION_ID)
SELECT r.ID,p.ID FROM @grants g JOIN dbo.ROLES r ON r.NAME=g.ROLE_NAME
JOIN dbo.PERMISSIONS p ON p.CODE=g.CODE
WHERE NOT EXISTS(SELECT 1 FROM dbo.ROLE_PERMISSIONS x WHERE x.ROLE_ID=r.ID AND x.PERMISSION_ID=p.ID);
IF EXISTS(SELECT 1 FROM @grants g WHERE NOT EXISTS(
SELECT 1 FROM dbo.ROLES r JOIN dbo.ROLE_PERMISSIONS rp ON rp.ROLE_ID=r.ID
JOIN dbo.PERMISSIONS p ON p.ID=rp.PERMISSION_ID WHERE r.NAME=g.ROLE_NAME AND p.CODE=g.CODE AND r.IS_ACTIVE=1 AND p.IS_ACTIVE=1))
THROW 51512,'Permission catalog incomplete.',1;
COMMIT;
END TRY
BEGIN CATCH
IF XACT_STATE()<>0 ROLLBACK;
THROW;
END CATCH;
"""
write("PROD-02-role-catalog.sql", seed)

# Design-time factories receive strictly fictitious connection details. EF script
# generation does not connect. Use a release checkout and installed EF CLI 10.0.3.
env = os.environ.copy()
env.update(Database__ServerName="offline.invalid", Database__Name="RelatedPartiesRegDB",
           Database__IntegratedSecurity="true", ASPNETCORE_ENVIRONMENT="Production",
           REGISTRY_MIGRATION_CONNECTION_STRING="Server=offline.invalid;Database=RelatedPartiesRegDB;Integrated Security=true;Encrypt=true")
raw = out / "main.generated.tmp"
try:
    subprocess.run(["dotnet", "ef", "migrations", "script", "0", "--idempotent",
                    "--context", "ConnectedPartiesDbContext", "--output", str(raw)],
                   cwd=project, env=env, check=True)
    main = read(raw)
finally:
    raw.unlink(missing_ok=True)
if any(marker not in main for marker in ("20261217100000_RemoveUserNoticeStoredProcedures", "20261218150000_SeedAuditLocalization")):
    raise RuntimeError("Generated main migration script is missing the latest required migration.")
# All execution through SQLCMD mode so a batch failure stops the rest.
header = ":ON ERROR EXIT\nIF DB_NAME()<>N'RelatedPartiesRegDB' THROW 51513,'Wrong database.',1;\nGO\n"
write("UAT-01-main-pending.sql", header + main)
try:
    subprocess.run(["dotnet", "ef", "migrations", "script", "0",
                    "--context", "ConnectedPartiesDbContext", "--output", str(raw)],
                   cwd=project, env=env, check=True)
    clean = read(raw)
finally:
    raw.unlink(missing_ok=True)
if any(marker not in clean for marker in ("20261217100000_RemoveUserNoticeStoredProcedures", "20261218150000_SeedAuditLocalization")):
    raise RuntimeError("Generated clean main migration script is incomplete.")
write("PROD-01-main-clean.sql", header +
      "IF EXISTS(SELECT 1 FROM sys.tables WHERE is_ms_shipped=0) THROW 51514,'Reset/empty database required.',1;\nGO\n" + clean)
changes = here.parent / "changes"
for target, source in {
    "UAT-00-inspect.sql": changes / "20261216-registry-cleanup-preflight.sql",
    "UAT-02-normalized-cutover.sql": changes / "20261215-registry-complete-cutover.sql",
    "UAT-03-retire-legacy.sql": here / "02-retire-legacy-registry.sql",
    "PROD-03-normalized-cutover.sql": changes / "20261215-registry-complete-cutover.sql",
    "PROD-05-retire-legacy.sql": here / "02-retire-legacy-registry.sql",
    "PROD-00-reset-empty-database.sql": here / "PROD-00-reset-empty-database.sql",
    "PROD-04-first-admin.sql": here / "PROD-04-first-admin.sql",
    "99-postflight.sql": here / "99-postflight.sql",
    "UAT-05-clear-test-data.sql": here / "UAT-05-clear-test-data.sql",
}.items():
    shutil.copyfile(source, out / target)
print(f"Generated SQL package: {out}. Review and rehearse on disposable SQL Server first.")
