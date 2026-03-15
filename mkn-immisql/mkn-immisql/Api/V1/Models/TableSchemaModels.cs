using System;
using System.ComponentModel.DataAnnotations;

namespace MknImmiSql.Api.V1.Models;

public class DefaulValueInfo
{
    [Required] public Boolean IsSpecified { get; set; }
    [Required] public Boolean IsNull { get; set; }
    [Required] public String Value { get; set; }
}

public class TableSchemaColumnInfo
{
    [Required] public String Name { get; set; }
    [Required] public String Type { get; set; }
    [Required] public Boolean IsPKey { get; set; }
    [Required] public Boolean IsNullable { get; set; }
    [Required] public DefaulValueInfo DefaultValue { get; set; }
}

public class TableSchemaInfo
{
    [Required] public TableSchemaColumnInfo[] Columns { get; set; }
}

public class PostTablesSchemaOutput
{
    [Required] public TableSchemaInfo Schema { get; set; }
}

public class GetTablesOutput
{
    [Required] public String[] Tables { get; set; }
}

public class GetSchemaRequest
{
    [Required] public String Name { get; set; }
}