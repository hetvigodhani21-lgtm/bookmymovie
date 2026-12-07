using BookMyMovie.Web.Models;
using BookMyMovie.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BookMyMovie.Web.Areas.Admin.Controllers;

[Area("Admin")]
[Authorize(Roles = Roles.Admin)]
public abstract class AdminControllerBase : Controller
{
    protected const int PageSize = 20;

    protected void Success(string message) => TempData[Flash.Success] = message;

    protected void Error(string message) => TempData[Flash.Error] = message;
}
