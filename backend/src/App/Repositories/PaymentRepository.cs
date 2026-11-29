using App.Database;
using App.DTOs;
using App.Enum;
using App.Models;
using Microsoft.EntityFrameworkCore;

namespace App.Repositories;


public interface IPaymentRepository : IBaseRepository<Payment>
{
    Task<Payment?> GetPaymentWithProviderId(
        string paymentProviderId, 
        CancellationToken cancellationToken = default);
    Task<List<PaymentResponseDto>> GetPaymetsByStatusAsync(
        DateTime? FromDate,
        DateTime? ToDate,
        PaymentStatus? status = null,
        int Limit = 50,
        int Offset = 0,
        CancellationToken cancellationToken = default);
    Task<PaymentStatisticsDto> GetPaymentsStatisticsAsync();
    Task<int> GetPendingPaymentsCountAsync();
    Task<decimal> GetTotalRevenueAsync();
}


public class PaymentRepository(AppDbContext context) : BaseRepository<Payment>(context), IPaymentRepository
{
    private readonly AppDbContext _context = context;

    public async Task<Payment?> GetPaymentWithProviderId(
        string paymentProviderId, 
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return await _context.Payments
            .FirstOrDefaultAsync(p => p.ProviderPaymentId == paymentProviderId);
    }

    public async Task<List<PaymentResponseDto>> GetPaymetsByStatusAsync(
        DateTime? FromDate,
        DateTime? ToDate,
        PaymentStatus? status = null,
        int Limit = 50,
        int Offset = 0,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        IQueryable<Payment> query = _context.Payments
            .AsNoTracking();
        
        if (FromDate.HasValue) query = query.Where(o => o.CreatedAt >= FromDate.Value);
        if (ToDate.HasValue) query = query.Where(o => o.CreatedAt <= ToDate.Value);
        if (status.HasValue) query = query.Where(p => p.Status == status);
        
        query = query
            .OrderByDescending(p => p.CreatedAt)
            .ThenBy(p => p.Id)
            .Skip(Offset)
            .Take(Limit);

        var result = await query.Select(p => new PaymentResponseDto
        {
            Id = p.Id,
            OrderId = p.OrderId,
            Amount = p.Amount,
            Status = p.Status,
            ProviderPaymentId = p.ProviderPaymentId,
            CreatedAt = p.CreatedAt,
            UpdatedAt = p.UpdatedAt
        })
        .ToListAsync();

        return result;
    }

    public async Task<PaymentStatisticsDto> GetPaymentsStatisticsAsync()
    {
        var stats = await _context.Payments
            .GroupBy(p => 1)
            .Select(g => new PaymentStatisticsDto
            {
                Total = g.Count(),
                Successfull = g.Count(p => p.Status == PaymentStatus.Succeeded),
                Failed = g.Count(p => p.Status == PaymentStatus.Failed),
                Pending = g.Count(p => p.Status == PaymentStatus.Pending),
                Refunded = g.Count(p => p.Status == PaymentStatus.Refunded),
                Revenue = g.Where(p => p.Status == PaymentStatus.Succeeded)
                    .Sum(p => (decimal?)p.Amount) ?? 0m
            })
            .FirstOrDefaultAsync();
        return stats ?? new PaymentStatisticsDto();
    }

    public async Task<int> GetPendingPaymentsCountAsync()
    {
        return await _context.Payments
            .Where(p => p.Status == PaymentStatus.Pending)
            .Select(p => p.Id)
            .CountAsync();
    }

    public async Task<decimal> GetTotalRevenueAsync()
    {
        return await _context.Payments
            .Where(p => p.Status == PaymentStatus.Succeeded)
            .SumAsync(p => p.Amount);
    }
}