using System;

namespace MknImmiSql.Core.SqlParser;

public class DoesNotExistException : Exception
{
    public DoesNotExistException(String message) : base(message) { }
}

public class ConflictException : Exception
{
    public ConflictException(String message) : base(message) { }
}

public class ParsingErrorException : Exception
{
    public ParsingErrorException(String message) : base(message) { }
}