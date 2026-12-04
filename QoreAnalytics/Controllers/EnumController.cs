using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using QoreAnalytics.Applications.Services;
using QoreAnalytics.DTOs.EnumDto;

namespace QoreAnalytics.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class EnumController : ControllerBase
    {
        private readonly EnumService _service;

        public EnumController(EnumService service)
        {
            _service = service;
        }

        [HttpGet("empresa")]
        public ActionResult<List<EnumDto>> ObterEmpresas()
        {
            var empresas = _service.Obter("empresas");
            return Ok(empresas);
        }
    }
}
