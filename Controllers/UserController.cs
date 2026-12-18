using System.Security.Claims;
using Backend.Models;
using Backend.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Backend.Controllers;

[Route("users")]
[ApiController]
public class UserController : ControllerBase
{
    private readonly UserService _userService;
    private readonly ILogger<UserController> _logger;

    public UserController(UserService userService, ILogger<UserController> logger)
    {
        _userService = userService;
        _logger = logger;
    }

    private bool IsAdmin() => User.IsInRole("Admin");

    [HttpGet]
    [Authorize]
    public async Task<IActionResult> ListUsers()
    {
        if (!IsAdmin())
        {
            return StatusCode(403, new { Message = "Admin privileges required." });
        }

        var users = await _userService.ListAsync();
        return Ok(users);
    }

    [HttpGet("{id:guid}")]
    [Authorize]
    public async Task<IActionResult> GetUser(Guid id)
    {
        if (!IsAdmin())
        {
            var email = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("sub");
            if (string.IsNullOrWhiteSpace(email))
            {
                return Unauthorized();
            }

            var callingUser = await _userService.GetByEmailAsync(email);
            if (callingUser == null || callingUser.Id != id)
            {
                return StatusCode(403, new { Message = "Access denied. You can only view your own profile." });
            }

            return Ok(callingUser);
        }

        var user = await _userService.GetAsync(id);
        if (user == null)
        {
            return NotFound(new { Message = "User not found." });
        }
        return Ok(user);
    }

    [HttpGet("approval-pending")]
    [Authorize]
    public async Task<IActionResult> GetPendingUsers()
    {
        if (!IsAdmin())
        {
            return StatusCode(403, new { Message = "Admin privileges required." });
        }

        var users = await _userService.GetPendingAsync();
        return Ok(users);
    }

    [HttpPost("employee")]
    public async Task<IActionResult> CreateUser([FromBody] Employee employee)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(ModelState);
        }

        try
        {
            var createdUser = await _userService.CreateAsync(employee);
            return CreatedAtAction(nameof(GetUser), new { id = createdUser.Id }, createdUser);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creating user");
            return BadRequest(new { ex.Message });
        }
    }

    [HttpPost("admin")]
    public async Task<IActionResult> CreateAdmin([FromBody] Admin admin)
    {
        if (!IsAdmin())
        {
            return StatusCode(403, new { Message = "Admin privileges required." });
        }

        if (!ModelState.IsValid)
        {
            return BadRequest(ModelState);
        }

        try
        {
            var createdUser = await _userService.CreateAsync(admin);
            if (createdUser is null) return BadRequest(new { Message = "User could not be created." });
            return CreatedAtAction(nameof(GetUser), new { id = createdUser.EmployeeId }, createdUser);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creating superuser");
            return BadRequest(new { ex.Message });
        }
    }

    [HttpPatch("{id:guid}/presets")]
    [Authorize]
    public async Task<IActionResult> UpdatePresets(Guid id, [FromBody] Preset? preset)
    {
        if (preset == null)
        {
            return BadRequest(new { Message = "Preset data is required." });
        }

        var success = await _userService.UpdatePresetsAsync(id, preset);
        if (!success)
        {
            return NotFound(new { Message = "User or associated desk not found." });
        }

        return Ok(new { Message = "Presets updated successfully." });
    }

    [HttpPatch("{id:guid}/approve")]
    [Authorize]
    public async Task<IActionResult> ApproveUser(Guid id, [FromBody] Approve approval)
    {
        if (!IsAdmin())
        {
            return StatusCode(403, new { Message = "Admin privileges required." });
        }

        switch (approval.Role.ToLower())
        {
            case "admin":
            {
                var success = await _userService.ApproveAdminAsync(id, approval.DepartmentIds);
                if (!success)
                {
                    return NotFound(new { Message = "Admin user not found." });
                }

                break;
            }
            case "cleaner":
            {
                if (approval.DepartmentIds == null || !approval.DepartmentIds.Any())
                {
                    return BadRequest(new { Message = "Cleaner role requires department IDs." });
                }
                var success = await _userService.ApproveCleanerAsync(id, approval.DepartmentIds);
                if (!success)
                {
                    return NotFound(new { Message = "Cleaner user or department not found." });
                }

                break;
            }
            case "default":
            case "employee":
            {
                if (approval.DeskId == null)
                {
                    return BadRequest(new { Message = "Employee role requires a desk ID." });
                }
                var success = await _userService.ApproveUserAsync(id, approval.DeskId.Value);
                if (!success)
                {
                    return NotFound(new { Message = "User or desk not found." });
                }

                break;
            }
            default:
                return BadRequest(new { Message = "User type is invalid." });
        }
        return Ok(new { Message = "User approved successfully." });
    }

    [HttpPatch("{id:guid}/reject")]
    [Authorize]
    public async Task<IActionResult> RejectUser(Guid id)
    {
        if (!IsAdmin())
        {
            return StatusCode(403, new { Message = "Admin privileges required." });
        }

        var success = await _userService.RejectAsync(id);
        if (!success)
        {
            return NotFound(new { Message = "User not found." });
        }

        return Ok(new { Message = "User rejected successfully." });
    }

    [HttpDelete("{id:guid}")]
    [Authorize]
    public async Task<IActionResult> DeleteUser(Guid id)
    {
        if (!IsAdmin())
        {
            return StatusCode(403, new { Message = "Admin privileges required." });
        }

        var success = await _userService.DeleteAsync(id);
        if (!success)
        {
            return NotFound(new { Message = "User not found." });
        }

        return Ok(new { Message = "User deleted successfully." });
    }

    [HttpGet("{id:guid}/desk")]
    [Authorize]
    public async Task<IActionResult> GetDesk(Guid id)
    {
        var desk = await _userService.GetDesk(id);

        if (desk is null)
        {
           return NotFound(new  { Message = "User's desk not found." });
        }

        return Ok(desk);
    }
    [HttpGet("{id:guid}/departments")]
    [Authorize]
    public async Task<IActionResult> GetDepartments(Guid id)
    {
        var departments = await _userService.GetDepartments(id);

        if (departments is null)
        {
            return NotFound(new { Message = "User's departments not found." });
        }

        return Ok(departments);
    }
}

public class Preset
{
    public double PresetHeight { get; set; } // preferred height (mm), stored in Desk.PreferredHeight
    public double? SecondHeight { get; set; } // other mode's height (mm), stored in Desk.SecondHeight
}

public class Approve
{
    public string Role { get; set; } = "";
    public Guid? DeskId { get; set; }
    public List<Guid>? DepartmentIds { get; }
}
