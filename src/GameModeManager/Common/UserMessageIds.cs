// Included libraries
using CounterStrikeSharp.API.Modules.UserMessages;

// Declare namespace
namespace GameModeManager.Common
{
    // Define class
    // The game's user messages by name, which a CS2 update keeps, rather than by number, which it can change. Full names,
    // as a part of one can match another ("VoteFailed" is also in "CCSUsrMsg_CallVoteFailed"). The number each had when
    // this was written is the fallback when its name isn't found. Only once a map has loaded: before that the game's list
    // of messages isn't there yet.
    public static class UserMessageIds
    {
        // Define class methods
        public static int Find(string name, int fallback)
        {
            try
            {
                return UserMessage.FindIdByName(name);
            }
            catch (Exception)
            {
                return fallback;
            }
        }

        // A new message to send, found the same way
        public static UserMessage Create(string name, int fallback) => UserMessage.FromId(Find(name, fallback));
    }
}
