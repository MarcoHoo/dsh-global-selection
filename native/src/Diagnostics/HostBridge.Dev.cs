using System.Collections.Generic;

namespace DshScreenKit
{
    internal sealed partial class HostBridge
    {
        public bool SendDevState(Dictionary<string, object> extra)
        {
            Dictionary<string, object> m = new Dictionary<string, object>();
            m["type"] = "dev-state";
            if (extra != null)
            {
                foreach (KeyValuePair<string, object> kv in extra) m[kv.Key] = kv.Value;
            }
            return Send(m);
        }
    }
}
