# CHUM - art bible

**One line:** a postcard above the waterline, a butcher's floor below it.

## Look

Stylised realism, in the neighbourhood of *Sea of Thieves* meeting *Dredge*. Chunky, readable silhouettes with slightly exaggerated proportions; honest PBR
materials; big shapes first, medium detail second, and almost no pixel-sized noise (it shimmers in a headset). Apes are appealing and a bit daft. Monsters are not
cute at all: they are heavy, scarred, wet animals that belong in a nightmare. The contrast between the two is the joke and the horror.

- **Day, above:** warm white-gold sun, saturated turquoise shallows, deep teal offshore, thick fair-weather clouds, humid haze that melts the horizon.
- **Below:** light dies fast. Green-blue at the surface, near-black by 25 m. Sun shafts, drifting motes, silhouettes before details.
- **Dusk:** the hero hour. Coral and amber sky, long shadows, rim light on every wet edge.
- **Night:** moonlit blue-black, never pure black; fires, lanterns, glowing lures and gill sacs are the only warm or saturated things.
- **Storm:** slate sky, white-capped 2 m waves, rain, lightning that shows what is under the raft for one frame.

## Palette (sRGB)

| Use | Values |
|---|---|
| Sea | deep `#0B3B4F`, mid `#1B7F8C`, shallow `#3FC9B8`, foam `#EAF7F2` |
| Sand | dry `#E9D3A1`, wet `#B08F62` |
| Jungle | shadow `#1F4A2A`, mid `#3F7F34`, sunlit `#8DB64A`, dead frond `#A98B4F` |
| Rock | warm grey `#7D776C`, basalt `#3A3B40`, moss `#66793A`, obsidian `#17161D` with violet sheen |
| Wood, rope | palm bark `#8C7355`, driftwood `#B7A58A`, cut wood `#C89A62`, rope `#C8A66B` |
| Metal | rust `#8A4B2B`, forged iron `#5B6067` |
| Blood | arterial `#C4161C`, body `#8E0B12`, old `#3C0508`, in water `#A3131A` fading to `#5A1A24` |
| Flesh | raw `#B23A3A`, fat `#E6CFA0`, bone `#E7DCC3` |
| Ripjaw | back `#1E3A3F`, flank `#4D6E68`, belly `#C9C3AE`, gills `#C2402F`, eyes `#F2A33A` |
| Hookmaw | hide `#4A3B45`, belly `#A98F86`, mouth `#7E1F2B`, lure `#6BF2D8` |
| Leviathan | back `#14202B`, plates `#2C4450`, belly `#8E9A8F`, gill sacs `#FF6A2B`, eyes `#FFE08A` |
| UI | slate `#10202B`, slot `#1C3340`, driftwood frame `#7B5B3E`, teal `#35D0BA`, coral `#FF5A4E`, gold `#F2B84B`, bone text `#F3EBDD`, muted `#8FA6A8` |

Roughness is what sells it: wet things are properly glossy, dry things properly matte. Nothing is pure black, pure white or fully saturated except blood and glows.

## Cast

- **The ape (you).** Original character. About 0.65 m tall. Big round-topped head on a barrel chest, very long strong arms, big expressive hands with four thick fingers,
  short bandy legs that dangle. Shaggy fur with clumped tufts at the cheeks, crown, elbows and shoulders (fur colour is the player's); bare leathery face, ears, chest patch,
  palms and soles. Heavy brow, wide amber-brown eyes, wide mouth that opens when you talk. A frayed rope belt and a sun-bleached neckerchief, nothing else.
  It must **not** resemble the Gorilla Tag character: ours has legs, a neck, a muzzle, a jaw, fur tufts and clothes.
- **Ripjaw.** 2.8 m. Long, laterally flattened, all muscle. A skull of fused bone plates with a heavy underslung jaw and a hedge of irregular needle teeth that do not fit in the
  mouth. Two small eyes a side. Raw red gill slashes. Torn, spined sail fin; a hooked tail. Old scars, broken teeth.
- **Hookmaw.** 9 m. A mouth with an animal behind it. The jaw unhinges past 90 degrees; two rows of teeth and a pair of inward-hooked fangs. A bioluminescent lure on a jointed stalk. Blubbery,
  barnacled, one milky blind eye. Thick clawed front fins that can haul it half onto a raft.
- **Leviathan.** 42 m. An armoured serpent. Crown of backswept horns, four-part jaw, a sail of spines, overlapping plates, and down the neck two rows of gill sacs that glow like coals before it strikes.

## Materials

Two families, so almost everything batches:
- **Props, items, raft, structures, rocks:** one material (`Chum/Prop`) sampling texture arrays. Meshes carry the array layer per vertex; tileable textures, no unique bakes.
- **Creatures and gore:** unique textures per model (`Chum/Creature`), with raw-flesh shading wherever a wound mark sits.

Third-party textures only if CC0 (ambientCG, Poly Haven). Log each one in `Docs/THIRD_PARTY.md` with its URL. No other outside art, no AI-generated logos, no real brands.
