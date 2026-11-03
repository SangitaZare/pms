using Microsoft.EntityFrameworkCore;

namespace Pms.Infrastructure.Persistence;

public static class SqlErrors
{
    /// <summary>True when a save failed because it broke the named unique index (SQL Server errors 2601 and 2627).</summary>
    public static bool IsUniqueViolation(DbUpdateException ex, string indexName) =>
        ex.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 } sql && sql.Message.Contains(indexName);
}
