using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace KeyLoop.Core
{
    /// <summary>
    /// Bağımlılıksız SQLite erişimi. Windows 10/11'de sistemle gelen winsqlite3.dll kullanılır;
    /// Linux'ta (testler) libsqlite3.so.0. Yalnızca gereken birkaç işlev sarılmıştır.
    /// </summary>
    public sealed class SqliteDb : IDisposable
    {
        const int SQLITE_OK = 0, SQLITE_ROW = 100, SQLITE_DONE = 101;
        const int OPEN_READONLY = 1, OPEN_READWRITE = 2;
        static readonly IntPtr TRANSIENT = new IntPtr(-1);

        interface INative
        {
            int open_v2(byte[] file, out IntPtr db, int flags, IntPtr vfs);
            int close_v2(IntPtr db);
            int prepare_v2(IntPtr db, byte[] sql, int n, out IntPtr stmt, IntPtr tail);
            int step(IntPtr stmt);
            int finalize(IntPtr stmt);
            int bind_text(IntPtr stmt, int i, byte[] v, int n, IntPtr d);
            IntPtr column_text(IntPtr stmt, int i);
            int column_bytes(IntPtr stmt, int i);
            int column_type(IntPtr stmt, int i);
            int changes(IntPtr db);
            IntPtr errmsg(IntPtr db);
            int busy_timeout(IntPtr db, int ms);
        }

        static class Win
        {
            const string L = "winsqlite3.dll";
            [DllImport(L, EntryPoint = "sqlite3_open_v2", CallingConvention = CallingConvention.StdCall)] public static extern int open_v2(byte[] f, out IntPtr db, int fl, IntPtr v);
            [DllImport(L, EntryPoint = "sqlite3_close_v2", CallingConvention = CallingConvention.StdCall)] public static extern int close_v2(IntPtr db);
            [DllImport(L, EntryPoint = "sqlite3_prepare_v2", CallingConvention = CallingConvention.StdCall)] public static extern int prepare_v2(IntPtr db, byte[] s, int n, out IntPtr st, IntPtr t);
            [DllImport(L, EntryPoint = "sqlite3_step", CallingConvention = CallingConvention.StdCall)] public static extern int step(IntPtr st);
            [DllImport(L, EntryPoint = "sqlite3_finalize", CallingConvention = CallingConvention.StdCall)] public static extern int finalize(IntPtr st);
            [DllImport(L, EntryPoint = "sqlite3_bind_text", CallingConvention = CallingConvention.StdCall)] public static extern int bind_text(IntPtr st, int i, byte[] v, int n, IntPtr d);
            [DllImport(L, EntryPoint = "sqlite3_column_text", CallingConvention = CallingConvention.StdCall)] public static extern IntPtr column_text(IntPtr st, int i);
            [DllImport(L, EntryPoint = "sqlite3_column_bytes", CallingConvention = CallingConvention.StdCall)] public static extern int column_bytes(IntPtr st, int i);
            [DllImport(L, EntryPoint = "sqlite3_column_type", CallingConvention = CallingConvention.StdCall)] public static extern int column_type(IntPtr st, int i);
            [DllImport(L, EntryPoint = "sqlite3_changes", CallingConvention = CallingConvention.StdCall)] public static extern int changes(IntPtr db);
            [DllImport(L, EntryPoint = "sqlite3_errmsg", CallingConvention = CallingConvention.StdCall)] public static extern IntPtr errmsg(IntPtr db);
            [DllImport(L, EntryPoint = "sqlite3_busy_timeout", CallingConvention = CallingConvention.StdCall)] public static extern int busy_timeout(IntPtr db, int ms);
        }

        static class Lin
        {
            const string L = "libsqlite3.so.0";
            [DllImport(L, EntryPoint = "sqlite3_open_v2")] public static extern int open_v2(byte[] f, out IntPtr db, int fl, IntPtr v);
            [DllImport(L, EntryPoint = "sqlite3_close_v2")] public static extern int close_v2(IntPtr db);
            [DllImport(L, EntryPoint = "sqlite3_prepare_v2")] public static extern int prepare_v2(IntPtr db, byte[] s, int n, out IntPtr st, IntPtr t);
            [DllImport(L, EntryPoint = "sqlite3_step")] public static extern int step(IntPtr st);
            [DllImport(L, EntryPoint = "sqlite3_finalize")] public static extern int finalize(IntPtr st);
            [DllImport(L, EntryPoint = "sqlite3_bind_text")] public static extern int bind_text(IntPtr st, int i, byte[] v, int n, IntPtr d);
            [DllImport(L, EntryPoint = "sqlite3_column_text")] public static extern IntPtr column_text(IntPtr st, int i);
            [DllImport(L, EntryPoint = "sqlite3_column_bytes")] public static extern int column_bytes(IntPtr st, int i);
            [DllImport(L, EntryPoint = "sqlite3_column_type")] public static extern int column_type(IntPtr st, int i);
            [DllImport(L, EntryPoint = "sqlite3_changes")] public static extern int changes(IntPtr db);
            [DllImport(L, EntryPoint = "sqlite3_errmsg")] public static extern IntPtr errmsg(IntPtr db);
            [DllImport(L, EntryPoint = "sqlite3_busy_timeout")] public static extern int busy_timeout(IntPtr db, int ms);
        }

        class WinN : INative
        {
            public int open_v2(byte[] f, out IntPtr db, int fl, IntPtr v) { return Win.open_v2(f, out db, fl, v); }
            public int close_v2(IntPtr db) { return Win.close_v2(db); }
            public int prepare_v2(IntPtr db, byte[] s, int n, out IntPtr st, IntPtr t) { return Win.prepare_v2(db, s, n, out st, t); }
            public int step(IntPtr st) { return Win.step(st); }
            public int finalize(IntPtr st) { return Win.finalize(st); }
            public int bind_text(IntPtr st, int i, byte[] v, int n, IntPtr d) { return Win.bind_text(st, i, v, n, d); }
            public IntPtr column_text(IntPtr st, int i) { return Win.column_text(st, i); }
            public int column_bytes(IntPtr st, int i) { return Win.column_bytes(st, i); }
            public int column_type(IntPtr st, int i) { return Win.column_type(st, i); }
            public int changes(IntPtr db) { return Win.changes(db); }
            public IntPtr errmsg(IntPtr db) { return Win.errmsg(db); }
            public int busy_timeout(IntPtr db, int ms) { return Win.busy_timeout(db, ms); }
        }

        class LinN : INative
        {
            public int open_v2(byte[] f, out IntPtr db, int fl, IntPtr v) { return Lin.open_v2(f, out db, fl, v); }
            public int close_v2(IntPtr db) { return Lin.close_v2(db); }
            public int prepare_v2(IntPtr db, byte[] s, int n, out IntPtr st, IntPtr t) { return Lin.prepare_v2(db, s, n, out st, t); }
            public int step(IntPtr st) { return Lin.step(st); }
            public int finalize(IntPtr st) { return Lin.finalize(st); }
            public int bind_text(IntPtr st, int i, byte[] v, int n, IntPtr d) { return Lin.bind_text(st, i, v, n, d); }
            public IntPtr column_text(IntPtr st, int i) { return Lin.column_text(st, i); }
            public int column_bytes(IntPtr st, int i) { return Lin.column_bytes(st, i); }
            public int column_type(IntPtr st, int i) { return Lin.column_type(st, i); }
            public int changes(IntPtr db) { return Lin.changes(db); }
            public IntPtr errmsg(IntPtr db) { return Lin.errmsg(db); }
            public int busy_timeout(IntPtr db, int ms) { return Lin.busy_timeout(db, ms); }
        }

        static readonly INative N = KeyCodes.IsWindows() ? (INative)new WinN() : new LinN();
        IntPtr db;

        static byte[] Z(string s) { var b = Encoding.UTF8.GetBytes(s ?? ""); var r = new byte[b.Length + 1]; Buffer.BlockCopy(b, 0, r, 0, b.Length); return r; }

        public SqliteDb(string path, bool write)
        {
            int rc;
            try { rc = N.open_v2(Z(path), out db, write ? OPEN_READWRITE : OPEN_READONLY, IntPtr.Zero); }
            catch (DllNotFoundException) { throw new InvalidOperationException("SQLite bileşeni (winsqlite3.dll) bu Windows'ta bulunamadı. GameLoop 7 veritabanı okunamıyor."); }
            catch (EntryPointNotFoundException) { throw new InvalidOperationException("Sistemdeki SQLite bileşeni beklenen işlevleri içermiyor."); }
            if (rc != SQLITE_OK) { string m = Err(); Dispose(); throw new InvalidOperationException("Veritabanı açılamadı (" + rc + "): " + m); }
            N.busy_timeout(db, 4000);
        }

        string Err() { try { return db == IntPtr.Zero ? "" : Marshal.PtrToStringAnsi(N.errmsg(db)); } catch { return ""; } }

        IntPtr Prep(string sql, params string[] args)
        {
            IntPtr st;
            int rc = N.prepare_v2(db, Z(sql), -1, out st, IntPtr.Zero);
            if (rc != SQLITE_OK) throw new InvalidOperationException("SQL hatası: " + Err());
            for (int i = 0; i < args.Length; i++)
            {
                var b = Encoding.UTF8.GetBytes(args[i] ?? "");
                N.bind_text(st, i + 1, b, b.Length, TRANSIENT);
            }
            return st;
        }

        static string Col(IntPtr st, int i)
        {
            if (N.column_type(st, i) == 5) return null; // NULL
            IntPtr p = N.column_text(st, i);
            int n = N.column_bytes(st, i);
            if (p == IntPtr.Zero) return null;
            var b = new byte[n];
            Marshal.Copy(p, b, 0, n);
            return Encoding.UTF8.GetString(b);
        }

        public List<string[]> Query(string sql, int cols, params string[] args)
        {
            var r = new List<string[]>();
            IntPtr st = Prep(sql, args);
            try
            {
                int rc;
                while ((rc = N.step(st)) == SQLITE_ROW)
                {
                    var row = new string[cols];
                    for (int i = 0; i < cols; i++) row[i] = Col(st, i);
                    r.Add(row);
                }
                if (rc != SQLITE_DONE) throw new InvalidOperationException("Sorgu hatası: " + Err());
            }
            finally { N.finalize(st); }
            return r;
        }

        public int Exec(string sql, params string[] args)
        {
            IntPtr st = Prep(sql, args);
            try
            {
                int rc = N.step(st);
                if (rc != SQLITE_DONE && rc != SQLITE_ROW) throw new InvalidOperationException("Yazma hatası (" + rc + "): " + Err());
                return N.changes(db);
            }
            finally { N.finalize(st); }
        }

        public void Dispose()
        {
            if (db != IntPtr.Zero) { try { N.close_v2(db); } catch { } db = IntPtr.Zero; }
        }
    }
}
