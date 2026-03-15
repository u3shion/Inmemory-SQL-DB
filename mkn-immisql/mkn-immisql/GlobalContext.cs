using System;

namespace MknImmiSql.Api.V1
{
    public class GlobalContext
    {
#nullable enable
        private static GlobalContext? _instance;
#nullable disable

        private String _token;

        private GlobalContext() 
        {
            _token = Guid.NewGuid().ToString("N");             
        }

        public static GlobalContext GetInstance() => _instance ??= new();

        public String Token => _token;
    }
}