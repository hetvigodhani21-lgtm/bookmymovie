using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using MySqlConnector;

namespace BookMyMovie.Web.Data;

public static class DbLocks
{
    /// <summary>
    /// Starts a READ COMMITTED transaction and locks the show's row. Every change to a show's seat
    /// reservations goes through this lock, so seat operations on one show run one at a time and can't
    /// deadlock on InnoDB gap locks. Lock order is always: show, booking, reservations, coupon.
    /// No HTTP calls may happen while the transaction is open.
    /// </summary>
    public static async Task<IDbContextTransaction> BeginShowTransactionAsync(
        this AppDbContext db, int showId, CancellationToken cancellationToken = default)
    {
        var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        try
        {
            await db.Database.ExecuteSqlAsync($"SELECT Id FROM Shows WHERE Id = {showId} FOR UPDATE WAIT 5", cancellationToken);
            return transaction;
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }
}

public static class MySqlErrors
{
    public static bool IsDuplicateKey(Exception exception) =>
        Find(exception)?.ErrorCode == MySqlErrorCode.DuplicateKeyEntry;

    /// <summary>Deadlock or lock-wait timeout: the operation can be retried.</summary>
    public static bool IsLockConflict(Exception exception) =>
        Find(exception)?.ErrorCode is MySqlErrorCode.LockDeadlock or MySqlErrorCode.LockWaitTimeout;

    private static MySqlException? Find(Exception? exception)
    {
        while (exception is not null)
        {
            if (exception is MySqlException mySqlException)
            {
                return mySqlException;
            }

            exception = exception.InnerException;
        }

        return null;
    }
}
