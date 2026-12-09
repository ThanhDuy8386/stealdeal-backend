using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using StealDeal.Services.Store.Application.Exceptions;
using StealDeal.Services.Store.Domain.Interfaces;
using StealDeal.Services.Store.Infrastructure.Persistence;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace StealDeal.Services.Store.Infrastructure.Repositories
{
    public class UnitOfWork : IUnitOfWork
    {
        private const int SqlDeadlockErrorNumber = 1205;
        private const int SqlUniqueIndexErrorNumber = 2601;
        private const int SqlUniqueConstraintErrorNumber = 2627;
        private const int MaxDeadlockRetries = 3;

        private readonly ApplicationDbContext _context;

        public UnitOfWork(ApplicationDbContext context)
        {
            _context = context;
        }

        public Task<int> SaveChangesAsync()
        {
            return _context.SaveChangesAsync();
        }

        public async Task ExecuteInTransactionAsync(Func<Task> action, CancellationToken cancellationToken = default)
        {
            for (var attempt = 1; ; attempt++)
            {
                await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);

                try
                {
                    await action();
                    await _context.SaveChangesAsync(cancellationToken);
                    await transaction.CommitAsync(cancellationToken);
                    return;
                }
                catch (Exception ex)
                {
                    try
                    {
                        await transaction.RollbackAsync(CancellationToken.None);
                    }
                    catch
                    {
                        // SQL Server may already have aborted/rolled back the transaction (e.g. deadlock victim).
                    }

                    _context.ChangeTracker.Clear();

                    if (IsSqlDeadlock(ex) && attempt < MaxDeadlockRetries)
                    {
                        await Task.Delay(TimeSpan.FromMilliseconds(25 * attempt), cancellationToken);
                        continue;
                    }

                    if (IsDuplicateProcessedMessage(ex))
                    {
                        throw new DuplicateProcessedMessageException(
                            "Message or aggregate event was already processed by another transaction.",
                            ex);
                    }

                    throw;
                }
            }
        }

        private static bool IsSqlDeadlock(Exception exception)
        {
            for (var current = exception; current != null; current = current.InnerException)
            {
                if (current is SqlException sqlEx && sqlEx.Number == SqlDeadlockErrorNumber)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsDuplicateProcessedMessage(Exception exception)
        {
            if (exception is not DbUpdateException)
            {
                return false;
            }

            for (var current = exception; current != null; current = current.InnerException)
            {
                if (current is SqlException sqlEx &&
                    (sqlEx.Number == SqlUniqueIndexErrorNumber || sqlEx.Number == SqlUniqueConstraintErrorNumber) &&
                    sqlEx.Message.Contains("IX_ProcessedMessages_", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
