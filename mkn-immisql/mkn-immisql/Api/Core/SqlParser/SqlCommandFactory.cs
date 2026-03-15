using System;
using System.Text.RegularExpressions;

namespace MknImmiSql.Core.SqlParser;

public static class SqlCommandFactory
{
    public static ISqlCommand Parse(String query)
    {
        var normalized = query.Trim().TrimEnd(';');

        if (normalized.StartsWith("CREATE TABLE", StringComparison.OrdinalIgnoreCase))
            return new CreateTableCommand(normalized);

        if (normalized.StartsWith("DROP TABLE", StringComparison.OrdinalIgnoreCase))
            return new DropTableCommand(normalized);

        if (normalized.StartsWith("INSERT INTO", StringComparison.OrdinalIgnoreCase))
            return new InsertCommand(normalized);

        if (normalized.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase))
            return new SelectCommand(normalized);

        if (normalized.StartsWith("UPDATE", StringComparison.OrdinalIgnoreCase))
            return new UpdateCommand(normalized);

        if (normalized.StartsWith("DELETE FROM", StringComparison.OrdinalIgnoreCase))
            return new DeleteCommand(normalized);

        throw new Exception("Unsupported SQL command.");
    }
}