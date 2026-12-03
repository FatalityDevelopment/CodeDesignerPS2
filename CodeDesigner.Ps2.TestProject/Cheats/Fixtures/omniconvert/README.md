# omniconvert reference conversions

Two of the conversions Code Designer Studio's `omniconvert-reference.json` holds: a corpus of raw codes covering
every command type encrypted to Action Replay MAX (`raw-to-armax`), and omniconvert's AR MAX encryption of it
converted back to raw (`armax-to-raw`). `.in` is the input, `.out` omniconvert's output; a `!<n>` line is
omniconvert's translation error `n` for that cheat (255: invalid code). AR MAX code ids came from MSVC's `rand()`
after `srand(1)`.

They were made by omniconvert 1.1.1 ([pyriell/omniconvert](https://github.com/pyriell/omniconvert)), built with a
command-line driver. omniconvert is under the GNU General Public License, version 2 or later (`COPYING`).
