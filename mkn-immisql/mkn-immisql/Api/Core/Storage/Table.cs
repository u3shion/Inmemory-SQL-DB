using System;
using System.Collections.Generic;
using System.Linq;

namespace MknImmiSql.Core.Storage;

public class Table
{
    public TableSchema Schema { get; set; }
    public List<List<Object>> Rows { get; set; }

    public Table(TableSchema schema, List<List<Object>> rows)
    {
        Schema = schema;
        Rows = rows;
    }
}
