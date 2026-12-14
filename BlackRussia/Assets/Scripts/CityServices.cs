using UnityEngine;

namespace BlackRussia
{
    /// <summary>
    /// Places the service points that make the city an RP world: the job centre, ATMs and food shops
    /// (ideas from the FiveM RP boilerplate: jobs, banking, food-shop). All sit on sidewalk corners next to road crossings.
    /// </summary>
    public static class CityServices
    {
        static TouchUi ui;

        public static void Init(TouchUi u)
        {
            ui = u;
            Place.Create("Центр занятости", "Войти", "Р", new Vector3(-8f, 0.3f, 8f), 135f, Palette.PanelBlue,
                () => JobSystem.Instance?.ShowJobMenu());

            // Центральные точки старого города плюс по паре банкоматов и магазинов в каждой «четверти» нового.
            Vector3[] atms =
            {
                new Vector3(-8f, 0.3f, -8f), new Vector3(34f, 0.3f, 34f), new Vector3(-34f, 0.3f, -34f), new Vector3(34f, 0.3f, -34f),
                Corner(126f, 42f, -1, -1), Corner(-126f, -42f, 1, 1), Corner(-126f, 126f, 1, -1), Corner(126f, -126f, -1, 1),
                Corner(-42f, -126f, 1, 1), Corner(42f, 126f, 1, -1), Corner(-168f, -42f, 1, 1), Corner(168f, 42f, -1, -1),
            };
            foreach (var p in atms) Place.Create("Банкомат", "Банкомат", "Б", p, 0f, Palette.CarGreen, OpenAtm);

            Vector3[] shops =
            {
                new Vector3(-34f, 0.3f, 34f), new Vector3(34f, 0.3f, 8f), new Vector3(-50f, 0.3f, -8f), new Vector3(8f, 0.3f, 34f), new Vector3(8f, 0.3f, -34f),
                Corner(-126f, 42f, 1, -1), Corner(126f, -42f, -1, 1), Corner(42f, -126f, -1, 1), Corner(-42f, 126f, -1, -1),
                Corner(-126f, -126f, 1, 1), Corner(126f, 126f, -1, -1), Corner(0f, -168f, 1, 1), Corner(0f, 168f, -1, -1),
            };
            foreach (var p in shops) Place.Create("Магазин", "Купить", "М", p, 0f, Palette.Brick, OpenShop);
        }

        /// <summary>Угол тротуара у перекрёстка (cx, cz): sx, sz = ±1 выбирают одну из четырёх сторон.</summary>
        static Vector3 Corner(float cx, float cz, int sx, int sz) => new Vector3(cx + sx * 8f, 0.3f, cz + sz * 8f);

        static string Rub(long v) => "₽" + v.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("ru-RU"));

        // ---- ATM ----

        static string AtmText() => $"Наличные: {Rub(Wallet.Money)}      На счёте: {Rub(Bank.Balance)}\nДеньги на счёте штраф полиции не тронет.";

        static void OpenAtm()
        {
            ui.ShowMenu("Банкомат", AtmText(), new[] { "Положить ₽1000", "Положить всё", "Снять ₽1000", "Снять всё", "Закрыть" }, i =>
            {
                if (i == 4) { ui.CloseMenu(); return; }
                long moved = i == 0 ? Bank.Deposit(1000) : i == 1 ? Bank.Deposit(Wallet.Money) : i == 2 ? Bank.Withdraw(1000) : Bank.Withdraw(Bank.Balance);
                ui.SetMoney(Wallet.Money);
                ui.SetMenuText((moved > 0 ? (i < 2 ? $"Внесено {Rub(moved)}.\n" : $"Снято {Rub(moved)}.\n") : "Нечего переводить.\n") + AtmText());
            });
        }

        // ---- Shop ----

        static string ShopText()
        {
            var n = NeedsSystem.Instance;
            string needs = n != null ? $"Сытость {Mathf.RoundToInt(n.Food * 100f)}%   Жажда {Mathf.RoundToInt(n.Water * 100f)}%" : "";
            return $"{needs}      Наличные: {Rub(Wallet.Money)}";
        }

        static void OpenShop()
        {
            ui.ShowMenu("Магазин", ShopText(), new[] { "Вода  ₽40", "Бургер  ₽120", "Обед  ₽200", "Патроны ₽150", "Закрыть" }, i =>
            {
                if (i == 4) { ui.CloseMenu(); return; }
                int price = i == 0 ? 40 : i == 1 ? 120 : i == 2 ? 200 : 150;
                if (Wallet.Money < price) { ui.SetMenuText("Не хватает денег.\n" + ShopText()); return; }
                Wallet.Add(-price);
                ui.SetMoney(Wallet.Money);
                if (i == 3)
                {
                    Combat.Instance?.AddAmmo(12);
                    ui.SetMenuText("Патроны куплены: 12 шт.\n" + ShopText());
                    return;
                }
                var n = NeedsSystem.Instance;
                if (n != null)
                {
                    if (i == 0) n.Consume(0f, 0.45f);
                    else if (i == 1) n.Consume(0.5f, 0f);
                    else n.Consume(0.6f, 0.4f);
                }
                ui.SetMenuText((i == 0 ? "Вы выпили воды.\n" : i == 1 ? "Вы съели бургер.\n" : "Вы пообедали.\n") + ShopText());
            });
        }
    }
}
