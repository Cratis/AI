# Migrate a relational schema in Go

Not supported in this SDK: Arc for Go has no relational provider, mapping or migration helpers. A relational table is owned by another service or by an application-owned database driver outside Arc. Change it with that owner's migration tool, following the default path and ordering in the skill, and apply the migration before deploying Go code that selects the new column. If another service owns the table, ask its owner for the change and query through that service.
