// Included libraries
using MenuManager;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Localization;
using CounterStrikeSharp.API.Modules.Menu;
using CounterStrikeSharp.API.Modules.Utils;
using CounterStrikeSharp.API.Modules.Timers;
using Timer = CounterStrikeSharp.API.Modules.Timers.Timer;

// Declare namespace
namespace GameModeManager.Votes
{
    // Define class
    // Player yes/no votes (change map, change mode, enable/disable a setting). Replaces CS2-CustomVotes.
    // One vote at a time. Shown as a PanoramaMenu menu ("menu") or the game's F1/F2 vote panel ("native"). The panel's only
    // title that needs no file on players' PCs is "Change current level to X?", so a vote passes X to use it. A vote that
    // passes nothing, like a setting, uses the menu, unless Votes.NativeTitleToken is set: then it shows its own title on the
    // panel, which players without the file that defines the token don't see at all. Maps and modes always keep the game's text.
    // A vote with its own answers always uses the menu, because the panel only has yes and no. It only reports the result.
    public class VoteService : IPluginDependency<Plugin, Config>
    {
        // Define class dependencies
        private Plugin? _plugin;
        private GameRules _gameRules;
        private NativeVote _nativeVote;
        private MapChooserBridge _mapChooser;
        private ServerManager _serverManager;
        private GameModeEvents _events;
        private PluginState _pluginState;
        private StringLocalizer _localizer;
        private ILogger<VoteService> _logger;
        private Config _config = new Config();

        // Define class constructor
        public VoteService(PluginState pluginState, IStringLocalizer iLocalizer, ILogger<VoteService> logger, GameRules gameRules, NativeVote nativeVote, MapChooserBridge mapChooser, ServerManager serverManager, GameModeEvents events)
        {
            _logger = logger;
            _gameRules = gameRules;
            _nativeVote = nativeVote;
            _mapChooser = mapChooser;
            _serverManager = serverManager;
            _events = events;
            _pluginState = pluginState;
            _localizer = new StringLocalizer(iLocalizer, "vote.prefix");
        }

        // Define class properties
        private ActiveVote? _vote;
        private readonly Dictionary<ulong, DateTime> _lastStarted = new();
        public bool InProgress => _vote != null;

        private class ActiveVote
        {
            public string Title = "";
            public Action OnPassed = () => { };
            public bool Native;
            public string NativeSubject = "";
            public int Needed;
            public Timer? Timer;
            public Timer? Watch;   // For a map vote starting meanwhile
            public HashSet<int> Eligible = new();
            public Dictionary<int, bool> Ballots = new();
            public List<string> Answers = new();
            public Dictionary<int, int> Picks = new();
            public int Yes => Ballots.Count(b => b.Value);
            public int No => Ballots.Count(b => !b.Value);
            public bool HasVoted(int slot) => Ballots.ContainsKey(slot) || Picks.ContainsKey(slot);
        }

        // Load config
        public void OnConfigParsed(Config config)
        {
            _config = config;
        }

        // Define on load behavior
        public void OnLoad(Plugin plugin)
        {
            _plugin = plugin;
            plugin.RegisterListener<Listeners.OnMapEnd>(() => Cancel());
            plugin.RegisterEventHandler<EventPlayerDisconnect>((@event, info) =>
            {
                var player = @event.Userid;
                if (_vote != null && player != null && _vote.Eligible.Remove(player.Slot))
                {
                    _vote.Ballots.Remove(player.Slot);
                    _vote.Picks.Remove(player.Slot);
                    // The share of the players still here: with the first number, those who left would count as No
                    _vote.Needed = Math.Min(_vote.Needed, NeededOf(_vote.Eligible.Count, _config.Votes.Percentage));
                    Server.NextFrame(Evaluate);
                }
                return HookResult.Continue;
            });
        }

        // Define class methods
        // The same rules for a vote that runs elsewhere (a mode vote on GG1's panel). Counts toward the caller's cooldown.
        public bool TryStartExternal(CCSPlayerController caller) => TryStartExternal(Caller.Of(caller));

        public bool TryStartExternal(Caller caller)
        {
            if (!CanStart(caller, out _))
                return false;

            _lastStarted[caller.SteamId] = DateTime.UtcNow;
            return true;
        }

        // Starts a yes/no vote. title is already localized (chat colours allowed). Returns false and tells the caller why
        // when the vote can't start.
        public bool StartYesNo(CCSPlayerController caller, string title, Action onPassed, string? nativeSubject = null, bool allowNative = true)
        {
            return StartYesNo(caller, () => title, onPassed, nativeSubject, allowNative);
        }

        // The same, with a title localized for each voter's menu and chat line. The native panel has one title for everyone.
        // allowNative false keeps the vote on the menu whatever the style.
        public bool StartYesNo(CCSPlayerController caller, Func<string> localizedTitle, Action onPassed, string? nativeSubject = null, bool allowNative = true)
        {
            return StartYesNo(Caller.Of(caller), localizedTitle, onPassed, nativeSubject, allowNative);
        }

        // From the web panel the caller has no player: the same rules, minus "you can't vote yourself"
        public bool StartYesNo(Caller caller, Func<string> localizedTitle, Action onPassed, string? nativeSubject = null, bool allowNative = true)
        {
            if (!CanStart(caller, out var voters))
                return false;

            string title = localizedTitle();
            // Maps and modes keep the game's own "Change current level to X?", which every player has. Only a vote without
            // one, like a setting, uses the custom text, which needs the file on players' PCs.
            string? titleToken = !allowNative || nativeSubject != null || string.IsNullOrWhiteSpace(_config.Votes.NativeTitleToken) ? null : _config.Votes.NativeTitleToken;
            var vote = new ActiveVote
            {
                Title = title,
                OnPassed = onPassed,
                // A vote with nothing to show on the panel stays on the menu
                Native = (nativeSubject != null || titleToken != null) && _config.Votes.Style.Equals("native", StringComparison.OrdinalIgnoreCase),
                NativeSubject = titleToken != null ? PlainText(title) : nativeSubject ?? "",
                Eligible = voters.Select(p => p.Slot).ToHashSet(),
                Needed = NeededOf(voters.Count, _config.Votes.Percentage),
            };
            _vote = vote;
            _lastStarted[caller.SteamId] = DateTime.UtcNow;

            PlayerFeedback.ChatAll(_localizer, "vote.started", caller.Name, localizedTitle);
            PlayerFeedback.ChatAll(_localizer, "general.votes-needed", 0, vote.Needed);

            if (vote.Native)
            {
                if (!_nativeVote.Start(voters, titleToken, vote.NativeSubject, Ballot, caller.Player))
                {
                    _logger.LogWarning("Native vote could not start; falling back to the menu");
                    vote.Native = false;
                }
            }
            if (!vote.Native)
            {
                foreach (var player in voters)
                {
                    using (MenuLanguages.For(player))
                        OpenBallotMenu(player, localizedTitle());
                }
            }

            vote.Timer = _plugin?.AddTimer(_config.Votes.Duration, () => Finish(timeUp: true), TimerFlags.STOP_ON_MAPCHANGE);
            vote.Watch = _plugin?.AddTimer(1.0f, GiveWayToMapVote, TimerFlags.REPEAT | TimerFlags.STOP_ON_MAPCHANGE);
            return true;
        }

        // Starts a vote on a question with its own answers, on each player's own menu. Returns false and tells the caller why
        // when the vote can't start.
        public bool StartChoice(CCSPlayerController caller, string question, List<string> answers)
        {
            if (!CanStart(Caller.Of(caller), out var voters))
                return false;

            var vote = new ActiveVote
            {
                Title = question,
                Answers = answers,
                Eligible = voters.Select(p => p.Slot).ToHashSet(),
            };
            _vote = vote;
            _lastStarted[caller.SteamID] = DateTime.UtcNow;

            PlayerFeedback.ChatAll(_localizer, "vote.started", caller.PlayerName, question);

            foreach (var player in voters)
                OpenChoiceMenu(player, vote);

            vote.Timer = _plugin?.AddTimer(_config.Votes.Duration, () => Finish(timeUp: true), TimerFlags.STOP_ON_MAPCHANGE);
            vote.Watch = _plugin?.AddTimer(1.0f, GiveWayToMapVote, TimerFlags.REPEAT | TimerFlags.STOP_ON_MAPCHANGE);
            return true;
        }

        // Yes votes a vote of so many players needs
        internal static int NeededOf(int players, int percentage) => Math.Max(1, (int)Math.Ceiling(players * percentage / 100.0));

        // GG1MapChooser starts its vote at the end of a map, or on RTV, and can't know of this one. Two at once share the screen
        // and the players' menus, and the map is the one that can't wait.
        private void GiveWayToMapVote()
        {
            if (_vote == null || !_mapChooser.VoteInProgress())
                return;
            _logger.LogInformation("Vote \"{Title}\" cancelled: a map vote started.", PlainText(_vote.Title));
            Cancel();
            PlayerFeedback.ChatAll(_localizer, "vote.map-vote-started");
        }

        // Tells the caller why when a vote can't start. A web panel caller has no player, so the "can you vote" check is skipped.
        private bool CanStart(Caller caller, out List<CCSPlayerController> voters)
        {
            voters = new();
            if (caller.Player != null && !caller.Player.ReallyValid())
                return false;

            if (!_config.Votes.Enabled)
            {
                PlayerFeedback.Send(caller, _localizer, "notify.vote", MenuNotice.Warning, "general.validation.disabled");
                return false;
            }
            if (_vote != null || _nativeVote.Active)
            {
                PlayerFeedback.Send(caller, _localizer, "notify.vote", MenuNotice.Warning, "vote.in-progress");
                return false;
            }
            if (_mapChooser.VoteInProgress())
            {
                PlayerFeedback.Send(caller, _localizer, "notify.vote", MenuNotice.Warning, "vote.map-vote-in-progress");
                return false;
            }
            // MatchZy runs the match: its maps, and what changes in it, are the match's
            if (MatchZyMatch.Series)
            {
                PlayerFeedback.Send(caller, _localizer, "notify.vote", MenuNotice.Warning, "vote.series");
                return false;
            }
            // While the map changes, a change the vote passed would be refused and its result lost
            if (_serverManager.MapChanging)
            {
                PlayerFeedback.Send(caller, _localizer, "notify.vote", MenuNotice.Warning, "general.validation.map-changing");
                return false;
            }
            if (!_config.Votes.AllowInWarmup && (_gameRules.WarmupRunning || _pluginState.Game.WarmupRunning))
            {
                PlayerFeedback.Send(caller, _localizer, "notify.vote", MenuNotice.Warning, "general.validation.warmup");
                return false;
            }
            if (_lastStarted.TryGetValue(caller.SteamId, out var last))
            {
                int wait = _config.Votes.Cooldown - (int)(DateTime.UtcNow - last).TotalSeconds;
                if (wait > 0)
                {
                    PlayerFeedback.Send(caller, _localizer, "notify.vote", MenuNotice.Warning, "vote.cooldown", wait);
                    return false;
                }
            }

            voters = EligiblePlayers();
            if (voters.Count < _config.Votes.MinPlayers)
            {
                PlayerFeedback.Send(caller, _localizer, "notify.vote", MenuNotice.Warning, "general.validation.minimum-players", _config.Votes.MinPlayers);
                return false;
            }
            if (caller.Player != null && !voters.Any(p => p.Slot == caller.Player.Slot))
            {
                PlayerFeedback.Send(caller, _localizer, "notify.vote", MenuNotice.Warning, "vote.not-eligible");
                return false;
            }
            return true;
        }

        // Cancels the running vote (map change, plugin unload)
        public void Cancel()
        {
            if (_vote == null)
                return;

            var vote = _vote;
            _vote = null;
            vote.Timer?.Kill();
            vote.Watch?.Kill();
            if (vote.Native)
                _nativeVote.End(false, "");
            else
                CloseBallots(vote);
        }

        // The ballot menu of players who haven't answered. Answering closes it.
        private static void CloseBallots(ActiveVote vote)
        {
            foreach (int slot in vote.Eligible.Where(slot => !vote.HasVoted(slot)))
            {
                CCSPlayerController? player = Utilities.GetPlayerFromSlot(slot);
                if (player != null && player.IsValid && MenuFactory.Api?.HasOpenedMenu(player) == true)
                    MenuFactory.Api.CloseMenu(player);
            }
        }

        private void OpenBallotMenu(CCSPlayerController player, string title)
        {
            IMenu? menu = MenuFactory.Api?.GetMenu(title);
            if (menu == null)
                return;

            MenuActions.Add(menu, _localizer.Localize("menu.yes"), (p, option) =>
            {
                MenuFactory.Api?.CloseMenu(p);
                Ballot(p, true);
            });
            MenuActions.Add(menu, _localizer.Localize("menu.no"), (p, option) =>
            {
                MenuFactory.Api?.CloseMenu(p);
                Ballot(p, false);
            });
            menu.Open(player);
        }

        private void OpenChoiceMenu(CCSPlayerController player, ActiveVote vote)
        {
            IMenu? menu = MenuFactory.Api?.GetMenu(vote.Title);
            if (menu == null)
                return;

            for (int i = 0; i < vote.Answers.Count; i++)
            {
                int answer = i;
                MenuActions.Add(menu, vote.Answers[answer], (p, option) =>
                {
                    MenuFactory.Api?.CloseMenu(p);
                    Pick(p, answer);
                });
            }
            menu.Open(player);
        }

        private void Pick(CCSPlayerController player, int answer)
        {
            var vote = _vote;
            if (vote == null || !player.IsValid || !vote.Eligible.Contains(player.Slot))
                return;

            vote.Picks[player.Slot] = answer;
            PlayerFeedback.Send(player, _localizer, "notify.vote", MenuNotice.Success, "vote.you-chose", vote.Answers[answer]);
            Evaluate();
        }

        private void Ballot(CCSPlayerController player, bool yes)
        {
            var vote = _vote;
            if (vote == null || !player.IsValid || !vote.Eligible.Contains(player.Slot))
                return;

            vote.Ballots[player.Slot] = yes;
            string _key = yes ? "vote.you-voted-yes" : "vote.you-voted-no";

            // The game's panel already says "You voted: YES", so no notification: only the chat line, when it would print anyway
            if (!vote.Native)
                PlayerFeedback.Send(player, _localizer, "notify.vote", MenuNotice.Success, _key);
            else if (PlayerFeedback.ChatLine)
            {
                using (MenuLanguages.For(player))
                    player.PrintToChat(_localizer.LocalizeWithPrefix(_key));
            }
            if (vote.Native)
                _nativeVote.UpdateCounts(vote.Yes, vote.No);
            Evaluate();
        }

        // Ends the vote early once the result can't change
        private void Evaluate()
        {
            var vote = _vote;
            if (vote == null)
                return;

            // Answers can't be decided early by a threshold: wait for everyone
            if (vote.Answers.Count > 0)
            {
                if (vote.Picks.Count >= vote.Eligible.Count)
                    Finish(timeUp: false);
                return;
            }

            int undecided = vote.Eligible.Count - vote.Ballots.Count;
            if (vote.Yes >= vote.Needed || vote.Yes + undecided < vote.Needed)
                Finish(timeUp: false);
        }

        private void Finish(bool timeUp)
        {
            var vote = _vote;
            if (vote == null)
                return;

            _vote = null;
            vote.Timer?.Kill();
            vote.Watch?.Kill();
            bool passed = vote.Yes >= vote.Needed;

            if (vote.Native)
                _nativeVote.End(passed, vote.NativeSubject);
            else
                CloseBallots(vote);

            if (vote.Answers.Count > 0)
            {
                ShowChoiceResult(vote);
                return;
            }

            PlayerFeedback.ChatAll(_localizer, passed ? "vote.passed" : "vote.failed", vote.Yes, vote.No, vote.Needed);
            _events.RaiseVoteFinished(PlainText(vote.Title), passed, vote.Yes, vote.No);
            _logger.LogInformation("Vote \"{Title}\" {Result}: {Yes} yes, {No} no, {Needed} needed{TimeUp}",
                PlainText(vote.Title), passed ? "passed" : "failed", vote.Yes, vote.No, vote.Needed, timeUp ? " (time up)" : "");

            if (passed)
                Server.NextFrame(vote.OnPassed);
        }

        private void ShowChoiceResult(ActiveVote vote)
        {
            var counts = vote.Answers.Select((answer, i) => (Answer: answer, Votes: vote.Picks.Count(p => p.Value == i))).ToList();
            int most = counts.Max(c => c.Votes);

            PlayerFeedback.ChatAll(_localizer, "vote.choice-results", vote.Title);
            foreach (var (answer, votes) in counts)
                PlayerFeedback.ChatAll(_localizer, "vote.choice-result", answer, votes);

            if (most == 0)
                PlayerFeedback.ChatAll(_localizer, "vote.choice-none");
            else if (counts.Count(c => c.Votes == most) > 1)
                PlayerFeedback.ChatAll(_localizer, "vote.choice-tie");
            else
                PlayerFeedback.ChatAll(_localizer, "vote.choice-winner", counts.First(c => c.Votes == most).Answer, most, vote.Picks.Count);

            _logger.LogInformation("Vote \"{Title}\" ended: {Result}", PlainText(vote.Title), string.Join(", ", counts.Select(c => $"{c.Answer} {c.Votes}")));
        }

        private List<CCSPlayerController> EligiblePlayers()
        {
            return Utilities.GetPlayers()
                .Where(p => p.ReallyValid() && (_config.Votes.AllowSpectators || p.Team != CsTeam.Spectator))
                .ToList();
        }

        // Chat colour codes are control characters; the native vote panel shows them as boxes
        private static string PlainText(string text) => new string(text.Where(c => !char.IsControl(c)).ToArray()).Trim();
    }
}
