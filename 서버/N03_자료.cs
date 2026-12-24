// N03 서버와 데이터베이스 - 자료 넣고 꺼내기
// 윈도우에 들어 있는 SQLite(winsqlite3.dll)를 쓴다. 자료는 파일 하나에 표로 저장된다.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace Sched
{
    public class Row : Dictionary<string, object>
    {
        public string S(string name) { object v; return TryGetValue(name, out v) && v != null ? v.ToString() : ""; }
        public long N(string name) { object v; return TryGetValue(name, out v) && v is long ? (long)v : 0; }
    }

    public class Db : IDisposable
    {
        const string DLL = "winsqlite3.dll";
        [DllImport(DLL)] static extern int sqlite3_open_v2(byte[] file, out IntPtr db, int flags, IntPtr vfs);
        [DllImport(DLL)] static extern int sqlite3_close_v2(IntPtr db);
        [DllImport(DLL)] static extern IntPtr sqlite3_errmsg16(IntPtr db);
        [DllImport(DLL)] static extern int sqlite3_changes(IntPtr db);
        [DllImport(DLL)] static extern int sqlite3_busy_timeout(IntPtr db, int ms);
        [DllImport(DLL, CharSet = CharSet.Unicode)] static extern int sqlite3_prepare16_v2(IntPtr db, string sql, int bytes, out IntPtr st, IntPtr tail);
        [DllImport(DLL, CharSet = CharSet.Unicode)] static extern int sqlite3_bind_text16(IntPtr st, int i, string text, int bytes, IntPtr free);
        [DllImport(DLL)] static extern int sqlite3_bind_int64(IntPtr st, int i, long n);
        [DllImport(DLL)] static extern int sqlite3_bind_null(IntPtr st, int i);
        [DllImport(DLL)] static extern int sqlite3_step(IntPtr st);
        [DllImport(DLL)] static extern int sqlite3_finalize(IntPtr st);
        [DllImport(DLL)] static extern int sqlite3_column_count(IntPtr st);
        [DllImport(DLL)] static extern int sqlite3_column_type(IntPtr st, int i);
        [DllImport(DLL)] static extern long sqlite3_column_int64(IntPtr st, int i);
        [DllImport(DLL)] static extern IntPtr sqlite3_column_text16(IntPtr st, int i);
        [DllImport(DLL)] static extern int sqlite3_column_bytes16(IntPtr st, int i);
        [DllImport(DLL)] static extern IntPtr sqlite3_column_name16(IntPtr st, int i);

        IntPtr db;
        bool inTx;
        readonly object gate = new object();      // 한 번에 한 요청만 자료를 만진다

        public Db(string file)
        {
            if (sqlite3_open_v2(Encoding.UTF8.GetBytes(file + "\0"), out db, 2 | 4 | 0x10000, IntPtr.Zero) != 0) throw new Exception("자료 파일을 열지 못했습니다: " + file);
            sqlite3_busy_timeout(db, 5000);
        }
        public void Dispose() { lock (gate) { if (db != IntPtr.Zero) sqlite3_close_v2(db); db = IntPtr.Zero; } }

        // 값은 반드시 ? 자리로 넘긴다. 글자를 이어 붙이면 고객이 적은 글이 명령으로 실행될 수 있다
        public List<Row> Q(string sql, params object[] args)
        {
            lock (gate)
            {
                IntPtr st;
                Check(sqlite3_prepare16_v2(db, sql, -1, out st, IntPtr.Zero));
                try
                {
                    for (int i = 0; i < args.Length; i++)
                    {
                        object v = args[i];
                        if (v == null) Check(sqlite3_bind_null(st, i + 1));
                        else if (v is string) Check(sqlite3_bind_text16(st, i + 1, (string)v, ((string)v).Length * 2, new IntPtr(-1)));
                        else Check(sqlite3_bind_int64(st, i + 1, Convert.ToInt64(v)));
                    }
                    var rows = new List<Row>();
                    int code;
                    while ((code = sqlite3_step(st)) == 100)
                    {
                        var row = new Row();
                        for (int i = 0, n = sqlite3_column_count(st); i < n; i++)
                        {
                            int type = sqlite3_column_type(st, i);
                            object v = null;
                            if (type == 1) v = sqlite3_column_int64(st, i);
                            else if (type != 5) { IntPtr p = sqlite3_column_text16(st, i); v = Marshal.PtrToStringUni(p, sqlite3_column_bytes16(st, i) / 2); }
                            row[Marshal.PtrToStringUni(sqlite3_column_name16(st, i))] = v;
                        }
                        rows.Add(row);
                    }
                    if (code != 101) Check(code);
                    return rows;
                }
                finally { sqlite3_finalize(st); }
            }
        }
        public Row One(string sql, params object[] args) { var r = Q(sql, args); return r.Count > 0 ? r[0] : null; }
        public int X(string sql, params object[] args) { lock (gate) { Q(sql, args); return sqlite3_changes(db); } }

        // 여러 일을 한 묶음으로 한다. 중간에 문제가 생기면 모두 없던 일이 된다
        public T Tx<T>(Func<T> work)
        {
            lock (gate)
            {
                if (inTx) return work();
                Q("BEGIN IMMEDIATE"); inTx = true;
                try { T result = work(); Q("COMMIT"); inTx = false; return result; }
                catch { inTx = false; Q("ROLLBACK"); throw; }
            }
        }
        void Check(int code) { if (code != 0) throw new Exception("SQLite " + code + ": " + Marshal.PtrToStringUni(sqlite3_errmsg16(db))); }

        // 자료 표. 이미 있으면 그대로 둔다
        public void Setup()
        {
            Q("PRAGMA journal_mode=WAL"); Q("PRAGMA foreign_keys=ON"); Q("PRAGMA secure_delete=ON");
            string[] all = {
                "users (id TEXT PRIMARY KEY, email TEXT UNIQUE, name TEXT NOT NULL, pw TEXT, created TEXT NOT NULL, agreed TEXT, deleted TEXT, fails INTEGER NOT NULL DEFAULT 0, locked INTEGER NOT NULL DEFAULT 0, donerev INTEGER NOT NULL DEFAULT 0)",
                "sessions (hash TEXT PRIMARY KEY, user_id TEXT NOT NULL, expires INTEGER NOT NULL)",
                "orgs (id TEXT PRIMARY KEY, name TEXT NOT NULL, plan TEXT NOT NULL, suspended INTEGER NOT NULL DEFAULT 0, created TEXT NOT NULL)",
                "members (org_id TEXT NOT NULL, user_id TEXT NOT NULL, role TEXT NOT NULL, joined TEXT NOT NULL, PRIMARY KEY (org_id, user_id))",
                "invites (hash TEXT PRIMARY KEY, org_id TEXT NOT NULL, role TEXT NOT NULL, expires INTEGER NOT NULL)",
                "calendars (id TEXT PRIMARY KEY, user_id TEXT, org_id TEXT, name TEXT NOT NULL, rev INTEGER NOT NULL DEFAULT 1)",
                "writers (calendar_id TEXT NOT NULL, user_id TEXT NOT NULL, PRIMARY KEY (calendar_id, user_id))",
                "events (id TEXT PRIMARY KEY, calendar_id TEXT NOT NULL REFERENCES calendars(id), kind TEXT NOT NULL, title TEXT NOT NULL, start TEXT NOT NULL, \"end\" TEXT NOT NULL, \"from\" TEXT NOT NULL, \"to\" TEXT NOT NULL, repeat TEXT NOT NULL, until TEXT NOT NULL, place TEXT NOT NULL, memo TEXT NOT NULL, days TEXT NOT NULL, skips TEXT NOT NULL, rev INTEGER NOT NULL, made_by TEXT NOT NULL, by TEXT NOT NULL, at TEXT NOT NULL)",
                "done (event_id TEXT NOT NULL, user_id TEXT NOT NULL, PRIMARY KEY (event_id, user_id))",
                "inquiries (id INTEGER PRIMARY KEY, user_id TEXT NOT NULL, body TEXT NOT NULL, at TEXT NOT NULL, reply TEXT NOT NULL DEFAULT '', replied TEXT)",
                "staff (id TEXT PRIMARY KEY, email TEXT UNIQUE NOT NULL, pw TEXT NOT NULL, otp TEXT NOT NULL, laststep INTEGER NOT NULL DEFAULT 0, fails INTEGER NOT NULL DEFAULT 0, locked INTEGER NOT NULL DEFAULT 0)",
                "staff_sessions (hash TEXT PRIMARY KEY, staff_id TEXT NOT NULL, expires INTEGER NOT NULL)",
                "audit (id INTEGER PRIMARY KEY, at TEXT NOT NULL, kind TEXT NOT NULL, who TEXT NOT NULL, what TEXT NOT NULL, target TEXT NOT NULL, ip TEXT NOT NULL)"
            };
            foreach (string t in all) Q("CREATE TABLE IF NOT EXISTS " + t);
            Q("CREATE INDEX IF NOT EXISTS ev_cal ON events(calendar_id)");
            Q("CREATE INDEX IF NOT EXISTS mem_user ON members(user_id)");
            // 접속·변경 기록은 고치거나 지울 수 없게 데이터베이스가 막는다 (N07, N08)
            Q("CREATE TRIGGER IF NOT EXISTS audit_u BEFORE UPDATE ON audit BEGIN SELECT RAISE(ABORT, 'audit'); END");
            Q("CREATE TRIGGER IF NOT EXISTS audit_d BEFORE DELETE ON audit BEGIN SELECT RAISE(ABORT, 'audit'); END");
        }
    }
}
