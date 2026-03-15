using System;
using System.Collections.Generic;
using System.Linq;

namespace MknImmiSql.Core.Storage;

public class Database
{
    private readonly Dictionary<String, Table> _tables = new();

    public IReadOnlyDictionary<String, Table> Tables => _tables;

    public Boolean CreateTable(TableSchema schema)
    {
        if (_tables.ContainsKey(schema.Name))
            return false;

        _tables[schema.Name] = new Table(schema, new List<List<Object>>());
        return true;
    }

    public Boolean DropTable(String name)
    {
        return _tables.Remove(name);
    }

    public Table GetTable(String name) => _tables.TryGetValue(name, out var table) ? table : null;

    public String[] ListTableNames() => _tables.Keys.ToArray();
}