using UnityEngine;

namespace BlackRussia
{
    /// <summary>The hero's money. Stored locally for now; Cloud Save comes once the backend services are switched on.</summary>
    public static class Wallet
    {
        const string Key = "br.money";
        const int StartMoney = 5000;
        static long money = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => money = -1;

        public static long Money
        {
            get
            {
                if (money < 0) money = PlayerPrefs.GetInt(Key, StartMoney);
                return money;
            }
        }

        public static void Add(long delta)
        {
            money = System.Math.Max(0L, Money + delta);
            PlayerPrefs.SetInt(Key, (int)System.Math.Min(money, int.MaxValue));
        }
    }
}
