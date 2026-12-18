namespace ScrapBreaker
{
    public sealed class VehicleCargoBed
    {
        public int Transfer(EconomyManager economy, bool withdraw)
        {
            return withdraw
                ? ScrapTransferService.TryTransferScrap(economy.cargo, economy.bag)
                : ScrapTransferService.TryTransferScrap(economy.bag, economy.cargo);
        }
    }
}
