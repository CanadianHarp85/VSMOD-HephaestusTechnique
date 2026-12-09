using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace HephaestusTechnique;

public sealed class SmithManual : ItemBook
{
    internal string Technique => Variant["technique"];

    internal static bool HasLearned(EntityAgent player, string technique) =>
        player.WatchedAttributes.GetBool($"hephtech-learned-{technique}");

    public override void OnHeldInteractStart(ItemSlot slot, EntityAgent byEntity, BlockSelection blockSel,
        EntitySelection entitySel, bool firstEvent, ref EnumHandHandling handling)
    {
        if (blockSel != null && byEntity.World.BlockAccessor.GetBlock(blockSel.Position) is ReferenceBlock) return;
        if (slot.Itemstack is not { } manual) return;
        if (!manual.Attributes.HasAttribute("text"))
        {
            manual.Attributes.SetString("title", manual.GetName());
            manual.Attributes.SetString("text", Lang.Get($"hephtech:page-{Technique}"));
        }
        if (firstEvent && byEntity is EntityPlayer { Player: IServerPlayer player } && !HasLearned(byEntity, Technique))
        {
            byEntity.WatchedAttributes.SetBool($"hephtech-learned-{Technique}", true);
            player.SendMessage(GlobalConstants.GeneralChatGroup,
                Lang.Get("hephtech:learned", manual.GetName()), EnumChatType.Notification);
        }
        base.OnHeldInteractStart(slot, byEntity, blockSel, entitySel, firstEvent, ref handling);
    }
}
