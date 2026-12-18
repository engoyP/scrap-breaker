using System;
using ScrapBreaker;

// Compiled by run_rules.ps1 against the same domain types used in Play Mode.
static class Phase1Rules
{
    static int checks;

    static void Check(bool value, string label)
    {
        if (!value) throw new Exception(label);
        checks++;
    }

    static void Main()
    {
        var limiter = new PeakLimiter(48000);
        var audio = new float[256];
        for (int i = 0; i < audio.Length; i += 2)
        {
            audio[i] = i % 8 < 4 ? .8f : -.8f; // reconstructed peak > 1 between samples
            audio[i + 1] = audio[i] / 2;
        }
        limiter.Process(audio, 2);
        Check(Math.Abs(audio[240]) < .65f && Math.Abs(audio[240]) > .4f, "intersample guard");
        Check(audio[241] == audio[240] / 2, "stereo gain link");
        audio = new float[64];
        audio[62] = 3;
        limiter.Process(audio, 2);
        audio = new float[64];
        limiter.Process(audio, 2);
        Check(audio[20] > .8f && audio[20] <= .89125f, "peak across callback boundary");

        var part = new PartState { id = 1, hp = 100 };
        Check(part.Hit(1, 2, 1000, 100, 15) == 0 && part.hp == 100, "hardness");
        Check(part.Hit(2, 2, 25, 100, 15) == 1 && part.paidMask == 1, "75 percent");
        var resumed = new PartState { id = part.id, hp = part.hp, paidMask = part.paidMask };
        Check(resumed.Hit(2, 2, 51, 100, 15) == 2 && resumed.paidMask == 7, "cross two thresholds");
        Check(resumed.Hit(2, 2, 1000, 100, 15) == 12 && resumed.paidMask == 15, "finish after resume");
        Check(resumed.Hit(2, 2, 10, 100, 15) == 0, "repeat kill");

        float heat = .5f;
        bool locked = false;
        Check(SawHeat.Tick(ref heat, ref locked, .01f, 0, false, true, true) && !locked && heat == .25f, "halve heat");
        heat = .9f;
        Check(SawHeat.Tick(ref heat, ref locked, .01f, 0, true, true, true) && heat == .45f, "hot push");
        heat = .999f;
        Check(!SawHeat.Tick(ref heat, ref locked, .1f, 0, true, false, false) && heat < .999f && !locked, "empty swing");
        Check(!SawHeat.Tick(ref heat, ref locked, .1f, 0, false, true, false) && heat > .9f, "blocked push");
        Check(SawHeat.Tick(ref heat, ref locked, 1, 0, true, false, true) && locked && heat == 1, "overheat");
        Check(!SawHeat.Tick(ref heat, ref locked, 1, 0, true, true, true) && locked && heat > .6f, "locked push");
        Check(!SawHeat.Tick(ref heat, ref locked, 1, 0, false, false, false) && locked, "swap retains lock");
        Check(!SawHeat.Tick(ref heat, ref locked, .6f, 1, true, false, true) && !locked, "cooling release");
        heat = .15f;
        locked = true;
        Check(!SawHeat.Tick(ref heat, ref locked, 0, 0, false, true, true) && !locked, "release threshold");
        Check(SawHeat.Tick(ref heat, ref locked, .1f, 0, true, false, true), "restart saw");
        var sorting = new PerkDraftSystem();
        for (int rank = 0; rank <= 4; rank++)
        {
            sorting.ranks[(int)Perk.Sorting] = rank;
            Check(sorting.SortingPercent == Math.Min(15, rank * 5), "sorting rank");
        }
        foreach (var pair in new[] { (999, 0, 115), (0, 999, 125), (15, 25, 140), (-1, -1, 100) })
        {
            var quote = new EconomyManager();
            quote.bag.count = 10;
            quote.bag.baseValue = 100;
            quote.Sell(quote.bag, pair.Item1, pair.Item2);
            Check(quote.wallet == pair.Item3, "independent quote caps");
        }
        var mode = new PlayerStateMachine();
        mode.SetVehicle(true);
        mode.Show(PlayMode.Draft);
        Check(!mode.Interactive && mode.Driving, "draft suspends driving");
        mode.Resume();
        Check(mode.Mode == PlayMode.Drive, "return to driving");

        var economy = new EconomyManager();
        var first = new InventorySystem(12) {count = 12, baseValue = 60};
        Check(ScrapTransferService.TryTransferScrap(first, economy.bag) == 12, "starter pickup");
        Check(ScrapTransferService.TryTransferScrap(first, economy.cargo) == 0, "duplicate collection");
        Check(economy.Sell(economy.bag, 0) == 12 && economy.wallet == 60, "starter revenue");
        Check(economy.Sell(economy.bag, 0) == 0 && economy.wallet == 60, "repeat sale");
        Check(economy.Buy(Upgrade.Bag24) && !economy.Buy(Upgrade.Bag24), "starter expansion");
        for (int i = 0; i < 12; i++)
        {
            economy.bag.count = 5;
            economy.bag.baseValue = 50;
            economy.Sell(economy.bag, 0);
        }
        Check(economy.Buy(Upgrade.Magnet) && economy.Buy(Upgrade.Saw) && economy.wallet == 60, "T1 budget");
        economy.cargo.count = 80;
        economy.cargo.baseValue = 2400;
        economy.Sell(economy.cargo, 999, 999);
        Check(economy.wallet == 3420 && economy.Buy(Upgrade.Trike), "140 percent and trike");
        var bed = new VehicleCargoBed();
        economy.bag.count = 12;
        economy.bag.baseValue = 60;
        economy.cargo.count = 78;
        economy.cargo.baseValue = 2340;
        Check(bed.Transfer(economy, false) == 2 && bed.Transfer(economy, false) == 0, "bed capacity");
        Check(bed.Transfer(economy, true) == 14 && economy.bag.baseValue + economy.cargo.baseValue == 2400
            && economy.bag.count + economy.cargo.count == 90, "mixed cargo conservation");

        for (int units = 1; units <= 80; units++)
        for (int available = 1; available <= 48; available++)
        {
            var stock = new InventorySystem(80) { count = units, baseValue = 7 * units + 1 };
            var bag = new InventorySystem(available);
            int moved = ScrapTransferService.TryTransferScrap(stock, bag);
            Check(moved == Math.Min(units, available) && bag.Valid && stock.Valid, "partial transfer");
            Check(ScrapTransferService.TryTransferScrap(bag, bag) == 0, "self-transfer");
            ScrapTransferService.TryTransferScrap(bag, stock);
            Check(stock.count == units && stock.baseValue == units * 7 + 1, "cargo round trip");
        }

        for (int seed = -50; seed < 50; seed++)
        {
            var draft = new PerkDraftSystem { seed = seed };
            var replay = new PerkDraftSystem { seed = seed };
            for (int i = 0; i < 3; i++)
            {
                draft.Refresh(economy, 31, 31);
                replay.Refresh(economy, 31, 31);
                var offer = draft.pending;
                draft.Refresh(economy, 31, 31);
                Check(offer == draft.pending && offer.Length == 3, "pending draft preserved");
                Check(offer[0] != offer[1] && offer[1] != offer[2] && offer[0] != offer[2], "distinct options");
                Check(string.Join(",", offer) == string.Join(",", replay.pending), "seed replay");
                draft.Choose(i, economy);
                replay.Choose(i, economy);
            }
            draft.Refresh(economy, 31, 31);
            Check(draft.pending.Length == 0 && draft.chosen == 3, "milestones exhausted");
        }
        Console.WriteLine(checks + " checks passed");
    }
}
