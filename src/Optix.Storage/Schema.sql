CREATE TABLE tenants(
  id TEXT PRIMARY KEY NOT NULL,
  name TEXT NOT NULL UNIQUE COLLATE NOCASE
) STRICT;

CREATE TABLE staff(
  tenant TEXT NOT NULL REFERENCES tenants(id),
  login TEXT NOT NULL COLLATE NOCASE,
  role TEXT NOT NULL CHECK(role IN ('owner','manager','viewer')),
  salt BLOB NOT NULL,
  digest BLOB NOT NULL,
  iterations INTEGER NOT NULL CHECK(iterations > 0),
  active INTEGER NOT NULL DEFAULT 1 CHECK(active IN (0,1)),
  PRIMARY KEY(tenant,login)
) STRICT;

CREATE TABLE units(
  tenant TEXT NOT NULL REFERENCES tenants(id),
  id TEXT NOT NULL,
  kind TEXT NOT NULL CHECK(kind IN ('company','store','warehouse')),
  name TEXT NOT NULL COLLATE NOCASE,
  parent TEXT,
  parent_kind TEXT GENERATED ALWAYS AS (
    CASE kind WHEN 'store' THEN 'company' WHEN 'warehouse' THEN 'store' END
  ) STORED,
  CHECK((kind='company') = (parent IS NULL)),
  PRIMARY KEY(tenant,id),
  UNIQUE(tenant,id,kind),
  FOREIGN KEY(tenant,parent,parent_kind) REFERENCES units(tenant,id,kind)
) STRICT;
CREATE UNIQUE INDEX unit_name ON units(tenant,kind,ifnull(parent,''),name);
PRAGMA user_version=1;
