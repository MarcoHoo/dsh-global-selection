using System;
using System.Collections.Generic;
using System.Globalization;
using System.Web.Script.Serialization;

namespace DshScreenKit
{
    // ---------------------------------------------------------------------
    // JSON (JavaScriptSerializer from System.Web.Extensions).
    // ---------------------------------------------------------------------
    internal static class Json
    {
        private static JavaScriptSerializer CreateSerializer()
        {
            JavaScriptSerializer s = new JavaScriptSerializer();
            s.MaxJsonLength = 64 * 1024 * 1024;
            s.RecursionLimit = 64;
            return s;
        }

        public static Dictionary<string, object> ParseObject(string line)
        {
            try
            {
                object o = CreateSerializer().DeserializeObject(line);
                return o as Dictionary<string, object>;
            }
            catch { return null; }
        }

        public static string Serialize(object o)
        {
            try { return CreateSerializer().Serialize(o); }
            catch { return null; }
        }

        public static string Str(Dictionary<string, object> d, string key)
        {
            object v;
            if (d == null || !d.TryGetValue(key, out v) || v == null) return null;
            string s = v as string;
            if (s != null) return s;
            if (v is bool) return ((bool)v) ? "true" : "false";
            return Convert.ToString(v, CultureInfo.InvariantCulture);
        }

        public static bool? Bool(Dictionary<string, object> d, string key)
        {
            object v;
            if (d == null || !d.TryGetValue(key, out v) || v == null) return null;
            if (v is bool) return (bool)v;
            string s = v as string;
            if (s != null)
            {
                bool b;
                if (bool.TryParse(s.Trim(), out b)) return b;
            }
            return null;
        }

        public static int? Int(Dictionary<string, object> d, string key)
        {
            object v;
            if (d == null || !d.TryGetValue(key, out v) || v == null) return null;
            try
            {
                if (v is int) return (int)v;
                if (v is long) return (int)(long)v;
                if (v is decimal) return (int)(decimal)v;
                if (v is double) return (int)(double)v;
                int n;
                if (v is string && int.TryParse((string)v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) return n;
            }
            catch { }
            return null;
        }

        public static Dictionary<string, object> Obj(Dictionary<string, object> d, string key)
        {
            object v;
            if (d == null || !d.TryGetValue(key, out v)) return null;
            return v as Dictionary<string, object>;
        }
    }
}
