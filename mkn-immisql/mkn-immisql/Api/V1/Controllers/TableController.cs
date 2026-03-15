using System;
using System.Linq;
using Microsoft.AspNetCore.Mvc;
using MknImmiSql.Api.V1.Models;
using MknImmiSql.Core.Storage;

namespace MknImmiSql.Api.V1.Controllers;

[ApiController]
[Route("api/v1/tables")]
public class TableController : ControllerBase
{
    private static readonly Database Db = new();

    [HttpGet("list")]
    public ActionResult<GetTablesOutput> ListTables()
    {
        return Ok(new GetTablesOutput { Tables = Db.ListTableNames() });
    }

    [HttpPost("schema")]
    public ActionResult<PostTablesSchemaOutput> GetSchema([FromBody] GetSchemaRequest body)
    {
        String tableName = body.Name.ToLower().Trim('"');
        var table = Db.GetTable(tableName);
        if (table == null)
            return NotFound();

        var columns = table.Schema.Columns.Select(c => new TableSchemaColumnInfo
        {
            Name = c.Name,
            Type = c.Type,
            IsPKey = c.IsPrimaryKey,
            IsNullable = c.IsNullable,
            DefaultValue = new DefaulValueInfo
            {
                IsSpecified = c.HasDefault,
                IsNull = c.IsDefaultNull,
                Value = c.HasDefault ? c.DefaultValue : ""
            }
        }).ToArray();

        return Ok(new PostTablesSchemaOutput
        {
            Schema = new TableSchemaInfo { Columns = columns }
        });
    }

    public static Database GetDatabase() => Db;
}