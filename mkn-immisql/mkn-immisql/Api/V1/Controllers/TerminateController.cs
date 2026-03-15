using System;
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Hosting;

namespace MknImmiSql.Api.V1;

public class TerminateService
{
    [Required] public String Token { get; set; }
}

[Route( "/api/v1/terminate" )]
public class TerminateController : Controller
{
    private readonly IHostApplicationLifetime _lifetime;
    
    public TerminateController( IHostApplicationLifetime lifetime )
    {
        _lifetime = lifetime;
    }
    [HttpPost]
    public IActionResult Post([FromBody] TerminateService body)
    {
        if (!ModelState.IsValid)
            return BadRequest(ModelState);

        String token = GlobalContext.GetInstance().Token;

        if (token != body.Token)
            return StatusCode(403);

        _lifetime.StopApplication();

        return Ok();
            
    }
}


