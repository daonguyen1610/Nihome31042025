namespace NihomeBackend.Services;

public static class SqlErrors
{
    public const string RetryCode = "CONCURRENT_UPDATE_RETRY";
    public const string RetryMessage = "Dữ liệu đang được người khác cập nhật. Tải lại rồi thử lại.";

    /// <summary>SQL Server chose this request as a deadlock victim; repeating it is safe.</summary>
    public static bool IsDeadlock(Exception error)
    {
        for (Exception? current = error; current is not null; current = current.InnerException)
            if (current is Microsoft.Data.SqlClient.SqlException { Number: 1205 }) return true;
        return false;
    }
}
