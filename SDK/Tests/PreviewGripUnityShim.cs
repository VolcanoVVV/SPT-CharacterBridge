// Unity interaction fixtures do not reference the game's EFT assemblies.
// PreviewGrip's production WeaponType overload still needs the small type
// surface below so the same source can be compiled and exercised in isolation.
namespace EFT.InventoryLogic {
    public class Item {
        public T TryCast<T>() where T : class => null;
    }
    public class Pistol : Item { }
    public class ThrowWeap : Item { }
    public class Weapon : Item { }
}
