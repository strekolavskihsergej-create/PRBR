using UnityEngine;

namespace BlackRussia
{
    /// <summary>The hero's cash. Stored locally for now; Cloud Save comes once the backend services are switched on.</summary>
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

        /// <summary>Forget the cached value so the next read comes from PlayerPrefs (after a cloud load).</summary>
        public static void Reload() => money = -1;

        public static void Add(long delta)
        {
            money = System.Math.Max(0L, Money + delta);
            PlayerPrefs.SetInt(Key, (int)System.Math.Min(money, int.MaxValue));
        }
    }

    /// <summary>
    /// The bank account (idea from the FiveM RP boilerplate "banking" resource). Money here is safe from police fines;
    /// cash is not. Deposits and withdrawals happen at an ATM.
    /// </summary>
    public static class Bank
    {
        const string Key = "br.bank";
        static long balance = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => balance = -1;

        public static long Balance
        {
            get
            {
                if (balance < 0) balance = PlayerPrefs.GetInt(Key, 0);
                return balance;
            }
        }

        public static void Reload() => balance = -1;

        static void Save() => PlayerPrefs.SetInt(Key, (int)System.Math.Min(balance, int.MaxValue));

        /// <summary>Moves up to <paramref name="amount"/> from cash to the account; returns what actually moved.</summary>
        public static long Deposit(long amount)
        {
            amount = System.Math.Min(amount, Wallet.Money);
            if (amount <= 0) return 0;
            balance = Balance + amount;
            Wallet.Add(-amount);
            Save();
            return amount;
        }

        /// <summary>Moves up to <paramref name="amount"/> from the account to cash; returns what actually moved.</summary>
        public static long Withdraw(long amount)
        {
            amount = System.Math.Min(amount, Balance);
            if (amount <= 0) return 0;
            balance = Balance - amount;
            Wallet.Add(amount);
            Save();
            return amount;
        }

        /// <summary>Money paid straight into the account (salaries, territory income).</summary>
        public static void Pay(long amount)
        {
            balance = Balance + System.Math.Max(0L, amount);
            Save();
        }
    }
}
