using App.Services;
using App.DTOs;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using App.Enum;

namespace App.Controllers;


[Authorize]
[ApiController]
[Route("api/[controller]")]
public class OrderController : ControllerBase
{
    private readonly IOrderService _service;
    private readonly Helper _helper;

    public OrderController(IOrderService service, Helper helper)
    {
        _service = service;
        _helper = helper;
    }

    [HttpPost]
    public async Task<IActionResult> CreateOrder(CancellationToken cancellationToken = default)
    {
        Guid userId = _helper.GetUserId();

        var order = await _service.CreateOrderAsync(userId, cancellationToken);

        return Ok(order);
    }

    [HttpGet("Orders")]
    public async Task<IActionResult> GetOrdersOfUser([FromQuery] FilterRequest filterRequest, CancellationToken cancellationToken = default)
    {
        Guid userId = _helper.GetUserId();

        var orders = await _service.GetOrdersByUserIdAsync(userId, filterRequest, cancellationToken);

        return Ok(orders);
    }

    [HttpGet("{orderId:guid}")]
    public async Task<IActionResult> GetOrderOfUser(Guid orderId, CancellationToken cancellationToken = default)
    {
        Guid userId = _helper.GetUserId();

        var order = await _service.GetOrderByUserIdAsync(userId, orderId, cancellationToken);

        return Ok(order);
    }

    [HttpDelete("{orderId:guid}/Cancel")]
    public async Task<IActionResult> CancelOrder(Guid orderId, CancellationToken cancellationToken = default)
    {
        Guid userId = _helper.GetUserId();

        await _service.CancelOrderAsync(userId, orderId, cancellationToken);

        return Ok("Order cancelled successfully");
    }

    [Authorize(Roles = "Seller")]
    [HttpGet("Orders/Seller")]
    public async Task<IActionResult> GetOrdersOfSeller([FromQuery] FilterRequest filterRequest, CancellationToken cancellationToken = default)
    {
        Guid sellerUserId = _helper.GetUserId();

        var orders = await _service.GetOrdersOfSellerAsync(sellerUserId, filterRequest, cancellationToken);

        return Ok(orders);
    }

    [Authorize(Roles = "Seller")]
    [HttpGet("{orderId:guid}/Seller/Detail")]
    public async Task<IActionResult> GetOrderWithItemsAndUser(Guid orderId, CancellationToken cancellationToken = default)
    {
        Guid userId = _helper.GetUserId();

        var order = await _service.GetOrderOfSellerWithItemAndUserAsync(userId, orderId, cancellationToken);

        return Ok(order);
    }

    [Authorize(Roles = "Moderator, Admin, Manager")]
    [HttpPut("{orderId:guid}/Status")]
    public async Task<IActionResult> UpdateStatusOfOrder(Guid orderId, UpdateOrderStatusDto orderStatusDto, CancellationToken cancellationToken = default)
    {
        await _service.UpdateOrderStatusAsync(orderId, orderStatusDto, cancellationToken);

        return Ok("Order status successfully updated");
    }

    [Authorize(Roles = "Moderator, Admin, Manager")]
    [HttpGet("Orders/Admin")]
    public async Task<IActionResult> GetOrders([FromQuery] FilterRequest filterRequest, OrderStatus? status, CancellationToken cancellationToken = default)
    {
        var orders = await _service.GetOrdersForAdminAsync(filterRequest, status, cancellationToken);

        return Ok(orders);
    }

    [Authorize(Roles = "Moderator, Admin, Manager")]
    [HttpGet("{orderId:guid}/Admin")]
    public async Task<IActionResult> GetOrder(Guid orderId, CancellationToken cancellationToken = default)
    {
        var order = await _service.GetOrderAdminAsync(orderId, cancellationToken);

        return Ok(order);
    }

    [Authorize(Roles = "Moderator, Admin, Manager")]
    [HttpGet("User/{userId:guid}/Admin")]
    public async Task<IActionResult> GetOrdersByUserId(Guid userId, [FromQuery] FilterRequest filterRequest, CancellationToken cancellationToken = default)
    {
        var orders = await _service.GetOrdersByUserIdAsync(userId, filterRequest, cancellationToken);

        return Ok(orders);
    }
}