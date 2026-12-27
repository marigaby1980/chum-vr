# Critique, round 1

SCORES: visual=3 layout=3 feel=3 consistency=3 completeness=3
Weakest image per dimension: visual butcher.png, layout pack_open.png (a 2 on its own), feel hunted.png, consistency butcher.png, completeness storm_night.png. These are stills, so motion, frame rate and headset comfort are not judged.

BIGGEST PROBLEM: The gore, which the player wanted to be overkill, does not read: in gore_death.png the torn body is a black smear behind a flat maroon tint, and in butcher.png the carcass looks like a shrink-wrapped plastic tube beside starburst stickers.

PER IMAGE:
(Positions are approximate x,y pixels from the top left of each 1600x1000 image.)

beach_day.png
1. [major] Clouds - Their edges break into a fine grid of dots and lines (1130-1230, 290-400), and the lone cloud at (815,175) is a smooth marshmallow lump. The grid shows in all seven day and dusk images, worst in hunt.png and hunted.png. - Sky fills up to half the view and this pattern will probably crawl as the head moves, so good lighting looks broken. - Smooth the cloud layer until no grid is visible at full size, fade cloud edges over a wider band, and break the lone lump into wisps.
2. [major] Dry sand in the foreground - The bottom half of the view is blurry, stretched lumps, right beside razor-sharp ripples in the wet sand. - Players move with their hands on the ground, so this is the surface they see closest and most. - Add a fine grain layer that fades in within about 8 m, raise the base texture resolution, and blend dry sand into wet over 1-2 m. It now switches along a line from (1030,550) to (1300,950).
3. [major] Arms on both gorillas - The grey one's axe arm folds into a sharp V with the elbow on the sand (550,655). The yellow one's raised elbow pinches to a spike (1127,580), and its planted forearm is a paler sleeve with a hard edge (1270,670). - Arms are the whole movement system, and these look like bent hoses. - Swing elbows out to the side and well off the ground, keep the arm's thickness through the bend, and match the forearm colour to the upper arm.
4. [minor] Fur at this distance - Grey looks like speckled stone and yellow like giraffe blotches. - The same style of character has lovely strands up close in crafting.png, so quality seems to drop as crew walk away. - Halve the contrast of the dark fur roots beyond about 3 m.
5. [minor] Camp board - Only the logo, the code K7QWPD and a red CLOSE GAME button are readable; crew names and the six tabs are specks. - The loudest item after the logo is a button that sounds like quitting. - Make crew names and tab labels about 2.5 times larger, and turn CLOSE GAME into a small outlined corner button worded for what it does.
6. [minor] Grass hill (700,450) - A flat green dome on a bare brown band, with a hard edge and no undergrowth. - The island's interior looks unfinished behind a strong beach. - Scatter the existing bushes and grass along the borders of green, soil and sand, and vary the green.

raft_dusk.png
1. [major] Crew against the sun - The gorilla by the lantern and the one behind the chest are bleached to yellow shapes with no faces, and the one with the spear is solid black. - You cannot tell who is who or what they are doing, and a white-out this large is harsh in a headset. - Halve the sun bloom, stop it washing over things in front of the sun, and add a cool sky fill so dark fur keeps its detail.
2. [major] Raft on the water - The logs show their full height, so the raft rests on top of the sea, with flat lavender sheets beside it at (1110,890) and (1360,845). - It feels like a model on a table, not something keeping you alive. - Sink it by a third of a log, darken and wet the logs at the waterline, and replace the sheets with broken foam that has holes and soft edges.
3. [minor] Logs seen from the side - Evenly spaced dark rings run their whole length, also in hunted.png and butcher.png. - They look like corrugated hose, while the end grain in hunt.png is convincing wood. - Run the bark grain along the log with irregular knots and cracks, and keep bands only where rope goes round.
4. [minor] Lantern (408,625) - Pale blue glass with no light on the post or deck. In storm_night.png the glass is teal but the post is lit yellow. - It looks switched off here and mismatched there. - Pick one flame colour for every scene and make glass, glow and cast light match.
5. [minor] Cloud scraps at (1215,185), (1255,200) and (335,388) - Tiny dotted specks floating alone. - They look like dirt on the view. - Remove clouds below a minimum size.

hunted.png
1. [major] Monster's head (450,680) - Mouth shut, snout pointing past the player to the lower left, eye at the waterline, and skin meeting the sea in a clean line with no wake. - This is the moment the game is built on, and it looks like a floating rock. - Aim the head at the player with jaws open at least 40 degrees and both eyes above water, and add a foam collar round the neck and a V-shaped wake.
2. [major] Player's right hand (1100,650) - Curled into two fused stubs with no clear thumb or fingers. - This hand should be grabbing a mate's, and it reads as a hoof. - Default to an open reaching hand with spread, separate fingers and a visible thumb whenever nothing is gripped.
3. [major] Player's left hand and the red patch under the surface (540,920 and 400,885) - The hand breaks into brown leaf-like shards, and the red patch has hard edges and cream squiggles. - You cannot tell blood from wound from reflection, and your own body looks glitched. - Cap the water distortion so things within arm's reach shift by no more than a finger's width, and make the blood a soft-edged cloud.
4. [minor] Yellow gorilla's spear - The tip points at the sky, away from the monster, and the arm and shaft cover the face. - The rescue loses its second half: nobody is fighting back. - Point the tip at the monster's head with the shaft beside the cheek.
5. [minor] Water - It changes character at about y=790, with dark glassy ripples outlined in white in front and milky streaks behind. - It looks like two different seas. - Blend the two over several metres and halve the brightness of the white outlines.
6. [minor] Droplet smudges in the sky (825,45), (1500,460), (1545,105) - Faint grey cells. - They look like marks on a texture, and a headset view has no camera lens for water to sit on. - Remove them.

underwater.png
1. [major] Surface overhead - A dim, flat blue band with no bright patch, sun, raft or shoreline. - The game is about getting out in seconds, and this view does not show where out is. - Use the much better surface from gore_death.png here too, with a bright patch overhead and dark raft or shore silhouettes against it.
2. [major] Bubbles (270,570) - Dozens of identical outlined rings with a white dot, in a ball, coming from nothing. The same effect is in gore_death.png. - They look like stickers pasted over the scene. - Drop the outlines, use soft highlights and mixed sizes (mostly tiny), send them up in a thin wobbling column from a mouth or splash, fade them with distance, and halve the count.
3. [major] Giant behind the left ripjaw (510,780) - The lure is a flat white disc that seems stuck to the ripjaw's belly (481,671), and the giant is a see-through box with a straight top edge and one row of teeth. - The best scare in the set reads as a bug. - Hang the lure clear of the ripjaw, bring it down to teal with a soft falloff, and let it light the brow, eyes and upper teeth so a face appears.
4. [minor] Third ripjaw (1150,720) - Its ghostly head pokes out of the right-hand ripjaw's rear. - They read as one two-headed body. - Move it at least a body length away.
5. [minor] Right-hand ripjaw's mouth - Teeth, gums and skin share the same green, and the inside is black. - The teeth are the threat and they blend in. - Use ivory teeth clearly lighter than the skin, and dark red gums and throat.
6. [minor] Open water - An empty blue gradient with specks. - Nothing gives depth, scale or direction. - Let the island slope or seabed show faintly through the fog.

gore_death.png
1. [major] Torn body (830,400) - Almost black on dark maroon and hidden behind bubbles; one raised hand is the only clear part. - The kill is the payoff and it cannot be seen. - Keep the water clear within about 1 m of the body, light it so flesh reads bright red and bone pale, and move the bubbles off it.
2. [major] Blood - A flat maroon tint over about half the view, with round blobs at its edges and a violet cast over blue water (1080,60). - It reads as a colour filter, not blood spreading. - Build a dense dark-red core at the bites that breaks into curling ribbons and thins at the edge, have it darken the water without turning violet, and leave the outer third of the view clear.
3. [major] Horizontal line at y=900 - A ruler-straight edge where the maroon stops and a dark blue slab begins. - It looks like the edge of the world. - Fade the seabed and far water to the same fog colour so no line shows.
4. [major] The two ripjaws - Mirrored poses, snouts touching at (785,610), jaws nearly shut on a scrap of flesh. - It looks like a kiss, not a feeding frenzy. - Clamp one onto the torso or a limb with its head twisted and flesh stretching, bring the other up from below with its mouth open, and give them different heights and curved bodies.
5. [minor] Right ripjaw's back (1100-1600, 440-510) - A row of pure white rectangles and a hard purple line along the spine. - It looks like chrome tiles. - Halve the shine on the back and blend the spine strip into the body.
6. [minor] Edges of the surface above (0-550, 100-350) - Hard torn flakes with bright outlines. - They look like cut paper and will probably flicker in motion. - Soften the edges and remove the outlines, keeping the bright centre.

hunt.png
1. [major] Splash (1100-1350, 520-700) - An even white-grey block of mist with clear glass beads, each about the size of a gorilla's head at that distance. - It has no force or direction, and the oversized beads shrink a house-sized monster. - Replace it with curved sheets and streaks thrown outward from the body, fist-sized or smaller droplets stretched along their path, only a thin layer of mist, and water streaming off the jaw and flipper.
2. [major] Lure (980,295) - A sliver of sky shows between the glowing ball and the cut-off white end of its stalk. - The hero monster looks broken at its most eye-catching point. - Seat the ball over the stalk tip, overlapping by about a quarter of the ball, and taper the tip.
3. [major] Ballista and its crew - Nobody touches the weapon. Orange has hands up by its head, yellow waves empty hands, and the harpoon line stops on bare skin at (1005,570) with no bolt or wound. - It looks like panic, not a hunt in progress. - Put both of orange's hands on the grips, looking along the bolt; give yellow a bolt or weapon; and show a bolt in a bleeding wound at the end of the line.
4. [minor] Monster's lower jaw (840,510) - A thin straight plank with no cheek or hinge. - The mouth opens like a box lid. - Thicken it by about half at the back and add stretched skin at the mouth corner, red gums and a throat.
5. [minor] Chest bands - The black straps stop at the lid's rim and curl into loose hooks (500,765 and 582,797). - It is the closest prop in the shot and looks half-modelled. - Run the straps down the front and back to the base, flush with the wood.
6. [minor] Brown flecks in the water by the front logs (1000,920) - Speckled orange-brown noise. - It looks like rust or a failed reflection. - Blur the raft's reflection and fade it at the edges.

butcher.png
1. [major] Carcass - An evenly glossy maroon tube with parallel ridges and no cuts, fat, ribs or muscle. The one patch of hide (640,440) has hard striped edges. - It looks like shrink-wrap, and nothing shows where to cut or what has been taken. - Keep teal hide on at least half of it; open real wounds with a pale fat rim, dark striped muscle and exposed ribs; keep shine to wet flesh; let blood run downward in patches.
2. [major] Blood splats on the deck - One starburst with needle-thin rays, repeated at (170,780), (410,640) and (60,570). It is pink on the logs and red on the planks, and it hangs across the gaps between logs. - It looks like firework stickers. - Use 6-8 irregular pools, drips and smears in one dark red, thicker in the middle, wrapped to the log curve and cut off at the gaps.
3. [major] Player's hands - The left shows two thick digits hovering over the carcass, on a tube of an arm with a ring seam at the elbow (340,850). The right hand's fingers stop beside the knife handle (1470-1520, 550-640). - These are in view all game and neither is touching or gripping anything. - Show all fingers and the thumb, rest the left hand on the hide, close the right hand around the wrapped grip, and carry the fur through the elbow.
4. [minor] Loot pieces - The cream blocks (290,478 and 190,605) look like soap or bread, and the red-and-white disc in orange's hand looks like a striped ball with fingers sunk into it. - Players cannot tell what they won. - Make blubber an irregular slab with hide on one face and pink on the other, make meat a ragged dark-red chunk with a fat or bone edge, and keep fingers on the surface.
5. [minor] Sea beside the carcass - Clean blue, with no blood and no foam where the body lies in it. - The goriest job in the game leaves no mark. - Add a soft-edged red slick reaching 2-3 m out and a foam line along the body.
6. [minor] Bone knife - Spotless white while everything else is red. - It looks as if it has never cut anything. - Put blood on the lower two thirds of the blade after the first cut.

pack_open.png
1. [major] Icons, counts and wear bars - They slide outward off their slots. The 7 and the drumstick's 2 hang off the right edge of the board, the bandage's 4 and the boom coconut's 3 are half hidden by the next slot, and on the left the pack, the bundle and the axe's bar stick out of their frames. - An inventory with unreadable counts fails at its main job. They seem to float in front of the board, so they would shift with every head movement. - Print counts and bars on the board surface, inside the slot's lower right corner with equal padding. Centre the 3D icons, fit them to about 80% of the slot, and keep them within 1 cm of the surface.
2. [major] Load card ("Anchor") - No weight total and no visible pointer on the coloured scale (if there is one, the hand covers it). "Leap out 29%" has no bar background and does not say 29% of what. - This number decides whether you escape the water. - Show current weight and limit as numbers, add a pointer, give the bar a full-length background, and use a plain label such as "Leap height".
3. [minor] Contrast - Slot frames are dark teal on black, and the stone, berries, ingot and drumstick sink into them. The empty part of the health, food and water bars is almost invisible. In crafting.png the "Poke a ring..." line and the empty queue rings have the same fault. - You have to hunt for items while something is hunting you. - Lift slot fills to a mid slate blue, frames and rings to 3:1, text to 4.5:1, show the bar backgrounds, and make the three bars about twice as long.
4. [minor] Body map - The figure is nearly invisible and shaped like a teddy bear, and only one of six slots has a label. - You cannot tell hand from hip from back. - Use a brighter, long-armed gorilla figure and label every slot in the style of "Body".
5. [minor] Item card - A name, a joke and a weight, then two thirds empty black. - The next card says "Drop something first", but nothing here says how, or what the tooth is for. - Show how to drop it and what it is used in, or shrink the card and enlarge the slots.
6. [minor] Player's wrists - The fur ends in flat orange and black splinters (1400,690 and 1560,730). - It looks like peeling bark, always in view. - Use short tufts that thin out over 3-4 cm into bare skin.

crafting.png
1. [major] Spear icons - Wooden Spear, Bone Spear, Harpoon and Iron Harpoon are near-identical hair-thin sticks, with the tips of the first three running into the top of their cards. - Players choose by picture, and the only part that differs is a few pixels. - Fill each card with the head and top third of the shaft, make wood, bone, barbs and dark iron clearly different, and do the same for the large preview.
2. [major] Hands over controls - The right hand covers the button beside Craft, and the left covers the only active queue ring, whose "x2" also sits on the ring's edge. In pack_open.png they hide the start of the item text and the end of the load scale. - Players cannot see what they are about to press. - Raise the board about 10 cm or rest the hands further out, keep controls away from the bottom corners, and move "x2" clear of the ring.
3. [minor] Recipe card states - At least five looks (teal with tick, teal with bench, dark with yellow anvil, dark with teal bench and grey name, dark with grey anvil) and no key. - "Missing materials" and "wrong station" look alike. - Let brightness mean materials only, and show the station symbol in one fixed place with a tick or cross.
4. [minor] "At the Workbench" pill - Outlined and sized like a button, directly above Craft. - Players will poke it. - Make it plain text with a tick and no outline.
5. [minor] Boom Coconut card - The name wraps to two lines and crowds both the icon and the lower border. - It breaks the grid's shared baseline. - Reserve a two-line name strip on every card, or set this name smaller.
6. [minor] Spear tip behind the board (1288,260) - It sticks up directly above the close button. - It looks attached to the menu. - Hide or lower held and stowed items while the board is open.

storm_night.png
1. [major] Splash (470-900, 625-790) - A flat blue-grey slab with a hard lower edge and beads along its top, brighter than the sea around it and empty. - It is the biggest thing on the horizon and looks like a missing asset. - Rebuild it as in hunt.png finding 1, darken it to the night light, and show it only with a fin, back or tail inside.
2. [major] Lightning - Hair-thin, broken into dots and dashes, starting in open air at (992,210), and casting no light on sea, sail or crew. - The storm's big moment looks like a glitch. - Draw a solid bolt at least 4 pixels wide with a soft blue glow, start it inside a cloud that lights up, and flash cold light across the water, sail and crew.
3. [major] Crew - Orange and yellow are evenly lit flat shapes with no shadow side, and the grey one (840,805) matches the splash behind it and reads as a ghost. - They look pasted onto the night. - Halve their brightness, light them warm from the lantern and cold from the sky, and check the grey one is drawn solid in front of the mist.
4. [minor] Rain - Long, evenly bright hairlines with wide gaps, and nothing landing on sea, logs or fur. - It looks like scratches on film. - Use 4-5 times as many streaks, shorter and fainter, in near, middle and far layers leaning with one wind, plus rings on nearby water and small splashes on the logs.
5. [minor] Wave crests - Smooth tops and a brushed-metal grain, with no whitecaps or spray. - The swell is big but does not feel violent. - Break the crests into foam and blow a little spray downwind.

KEEP:
- Crew design: long arms, short legs, strand fur, expressive eyes, rope belt, bandana, one colour per player. Orange in hunted.png and crafting.png is the benchmark.
- Ripjaw head: armoured brow, paired amber eyes, long teeth.
- hunt.png composition and the monster's scale over the raft.
- The outstretched-hand framing in hunted.png.
- Raft kit: rope lashings, end-grain logs, woven sail with the red handprint.
- Dusk palette, and the skeleton island and wrecks as horizon landmarks.
- The bright centre of the surface in gore_death.png and the light shafts in underwater.png.
- The idea of a giant lurking behind the smaller hunters.
- Palms, driftwood, and the camp mast with banner, crow's nest and life ring.
- Storm swell size and cloud lighting.
- UI type, the teal, gold and red accents, category counts, ingredient rows with ticks, the dry item jokes, and the locked "8 more with a Leviathan Pack" row.

SINCE LAST ROUND: first round.

VERDICT: SEND BACK. No dimension reaches 4, and every image has at least two major issues. After the gore, the best returns are the faults that repeat across images (player hands, splashes and bubbles, clouds) and the misaligned pack slots.
