using System;
using System.Collections.Generic;

namespace MknImmiSql.Core.Storage;

public class TableColumn
{
    public String Name { get; set; }
    public String Type { get; set; }
    public Boolean IsPrimaryKey { get; set; }
    public Boolean IsNullable { get; set; }
    public Boolean HasDefault { get; set; }
    public Boolean IsDefaultNull { get; set; }
    public String DefaultValue { get; set; }
    public Int32 SerialCounter { get; set; } = 0;
}

public class TableSchema
{
    public String Name { get; set; }
    public List<TableColumn> Columns { get; set; }
}
