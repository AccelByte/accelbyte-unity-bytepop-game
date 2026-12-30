using UnityEngine;
namespace BytePop
{
    [CreateAssetMenu(menuName="Byte Pop/Theme")]
    public sealed class BytePopTheme : ScriptableObject
    {
        public Font font, displayFont;
        public Sprite avatar, music, effects, switchOn, switchOff, knob, gold, blue;
        public Material avatarMask;
        public Color ink=new Color(.29f,.38f,.5f),muted=new Color(.50f,.57f,.64f),error=new Color(.78f,.34f,.38f);
        public Color primaryShadow=new Color(.13f,.55f,.31f),destructiveShadow=new Color(.78f,.30f,.36f);
        public float panelRadius=18,modalRadius=25,buttonRadius=13,cardRadius=12;
        public Sprite accountEmail,accountLink,accountBook,accountPerson,accountVerified,accountEye;
        public Sprite itemPlaceholder;
        public Sprite shopAwning, coinBundleArt, playIcon, homeMascot;
        public Sprite loginMascot, navigationPlate;
        public Texture2D mascotBurst;
        public Sprite challengeBackplate;
        public Sprite goldByte, rushIcon;
        public Sprite accountSecondary, providerButton;
        public Sprite primary,destructive,panel,modal,card,star,gift,device,warning,shop,game,celebration,sun,coin,hammer;
    }
}
