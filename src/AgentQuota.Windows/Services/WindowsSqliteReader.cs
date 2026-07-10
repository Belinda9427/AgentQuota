using System.Runtime.InteropServices;

namespace AgentQuota.Windows.Services;

internal static class WindowsSqliteReader
{
    private const int SqliteOk = 0;
    private const int SqliteRow = 100;
    private const int OpenReadOnly = 0x00000001;

    public static string? QuerySingleValue(string databasePath, string key)
    {
        if (!File.Exists(databasePath))
        {
            return null;
        }

        IntPtr database = IntPtr.Zero;
        IntPtr statement = IntPtr.Zero;
        IntPtr filename = IntPtr.Zero;
        try
        {
            filename = Marshal.StringToCoTaskMemUTF8(databasePath);
            if (sqlite3_open_v2(filename, out database, OpenReadOnly, IntPtr.Zero) != SqliteOk)
            {
                return null;
            }

            sqlite3_busy_timeout(database, 1500);
            const string sql = "SELECT value FROM ItemTable WHERE key = ?1 LIMIT 1";
            if (sqlite3_prepare_v2(database, sql, -1, out statement, IntPtr.Zero) != SqliteOk)
            {
                return null;
            }

            if (sqlite3_bind_text(statement, 1, key, -1, new IntPtr(-1)) != SqliteOk ||
                sqlite3_step(statement) != SqliteRow)
            {
                return null;
            }

            var pointer = sqlite3_column_text(statement, 0);
            return pointer == IntPtr.Zero ? null : Marshal.PtrToStringUTF8(pointer)?.Trim();
        }
        catch (DllNotFoundException)
        {
            return null;
        }
        finally
        {
            if (statement != IntPtr.Zero)
            {
                sqlite3_finalize(statement);
            }

            if (database != IntPtr.Zero)
            {
                sqlite3_close(database);
            }

            if (filename != IntPtr.Zero)
            {
                Marshal.FreeCoTaskMem(filename);
            }
        }
    }

    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_open_v2(IntPtr filename, out IntPtr database, int flags, IntPtr vfs);

    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
    private static extern int sqlite3_prepare_v2(IntPtr database, string sql, int bytes, out IntPtr statement,
        IntPtr tail);

    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl, CharSet = CharSet.Ansi)]
    private static extern int sqlite3_bind_text(IntPtr statement, int index, string value, int bytes,
        IntPtr destructor);

    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_step(IntPtr statement);

    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern IntPtr sqlite3_column_text(IntPtr statement, int column);

    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_finalize(IntPtr statement);

    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_close(IntPtr database);

    [DllImport("winsqlite3.dll", CallingConvention = CallingConvention.Cdecl)]
    private static extern int sqlite3_busy_timeout(IntPtr database, int milliseconds);
}
