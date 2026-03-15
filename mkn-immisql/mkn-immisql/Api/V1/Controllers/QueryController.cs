using System;
using System.Linq;
using Microsoft.AspNetCore.Mvc;
using MknImmiSql.Api.V1.Models;
using MknImmiSql.Core.SqlParser;
using static MknImmiSql.Api.V1.Controllers.TableController;

namespace MknImmiSql.Api.V1.Controllers;

[ApiController]
[Route("api/v1/query")]
public class QueryController : ControllerBase
{
    [HttpPost]
    public IActionResult Post([FromBody] QueryRequest request)
    {
        try
        {
            var command = SqlCommandFactory.Parse(request.Query);
            var (schema, result) = command.Execute(GetDatabase());

            var columns = schema.Columns.Select(c => new TableSchemaColumnInfo
            {
                Name = c.Name,
                Type = c.Type,
                IsPKey = c.IsPrimaryKey,
                IsNullable = c.IsNullable,
                DefaultValue = new DefaulValueInfo
                {
                    IsSpecified = c.HasDefault,
                    IsNull = c.IsDefaultNull,
                    Value = c.DefaultValue
                }
            }).ToArray();

            return Ok(new
            {
                schema = new { columns },
                result
            });
        }
        catch (DoesNotExistException ex)
        {
            return StatusCode(404, new { error = ex.Message });
        }
        catch (ConflictException ex)
        {
            return StatusCode(409, new { error = ex.Message });
        }
        catch (ParsingErrorException ex)
        {
            return StatusCode(400, new { error = ex.Message });
        }
        catch (Exception ex)
        {
            return BadRequest(new { error = ex.Message });
        }

    }
}
