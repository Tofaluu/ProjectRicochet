using System.Security.Cryptography;
using System.Text;

namespace BackendServer.Services
{
    /// <summary>
    /// What leaderboards call players who never chose a name, e.g. "Swift Otter": the same everywhere, always. Changing or
    /// reordering the words renames everyone who has one.
    /// </summary>
    public static class Nicknames
    {
        // Short, and kind in every combination.
        public static readonly string[] Adjectives =
        {
            "Swift", "Lucky", "Quiet", "Bold", "Brave", "Calm", "Clever", "Cosmic", "Daring", "Eager",
            "Epic", "Gentle", "Happy", "Jolly", "Keen", "Kind", "Lively", "Mellow", "Merry", "Mighty",
            "Nimble", "Noble", "Proud", "Quick", "Royal", "Sharp", "Shiny", "Sunny", "Super", "Witty",
            "Zippy", "Cheery", "Cozy", "Bright", "Breezy", "Steady", "Trusty", "Snowy", "Peppy", "Plucky",
        };

        public static readonly string[] Animals =
        {
            "Otter", "Fox", "Heron", "Panda", "Badger", "Falcon", "Koala", "Lynx", "Tiger", "Wolf",
            "Owl", "Puffin", "Penguin", "Dolphin", "Turtle", "Rabbit", "Gecko", "Finch", "Hawk", "Eagle",
            "Lion", "Bison", "Moose", "Elk", "Seal", "Sparrow", "Swan", "Crane", "Raven", "Toucan",
            "Lemur", "Hedgehog", "Squirrel", "Cheetah", "Jaguar", "Pelican", "Alpaca", "Llama", "Corgi", "Kiwi",
        };

        public static string For(string guestId)
        {
            // From a hash: the id itself is a secret.
            byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(guestId));
            return $"{Adjectives[BitConverter.ToUInt32(hash) % Adjectives.Length]} {Animals[BitConverter.ToUInt32(hash, 4) % Animals.Length]}";
        }
    }
}
