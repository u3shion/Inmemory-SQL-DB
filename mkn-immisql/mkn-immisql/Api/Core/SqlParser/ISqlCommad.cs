using System;
using System.Collections.Generic;
using MknImmiSql.Core.Storage;

namespace MknImmiSql.Core.SqlParser;

public interface ISqlCommand
{
    (TableSchema Schema, List<List<String>> Result) Execute(Database database);
}