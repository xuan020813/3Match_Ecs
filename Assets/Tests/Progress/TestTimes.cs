using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Match3.Tests.Progress
{
    /// <summary>每一项测试上次跑了多少秒，用来估还要多久。关掉 Unity 就忘了。</summary>
    [Serializable]
    sealed class TestTimes
    {
        [SerializeField] List<string> keys = new List<string>();
        [SerializeField] List<double> seconds = new List<double>();
        Dictionary<string, int> places;   // 重新编译以后要重建

        public double? Of(string key) => Places.TryGetValue(key, out int at) ? seconds[at] : (double?)null;

        /// <summary>平均一项多少秒，一项都没有记过就是 null。</summary>
        public double? Average => seconds.Count == 0 ? (double?)null : seconds.Average();

        public void Put(string key, double cost)
        {
            if (Places.TryGetValue(key, out int at)) { seconds[at] = cost; return; }
            Places[key] = keys.Count;
            keys.Add(key);
            seconds.Add(cost);
        }

        Dictionary<string, int> Places
        {
            get
            {
                if (places != null) return places;
                places = new Dictionary<string, int>();
                for (int i = 0; i < keys.Count; i++) places[keys[i]] = i;
                return places;
            }
        }
    }
}
