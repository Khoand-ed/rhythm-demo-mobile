// 两边都编译这一份 / Compiled by BOTH sides: Unity compiles it here, and
// Promuse.Contracts.csproj links it by relative path, the same way
// Promuse.Scoring links the game's scoring rules. One definition of the wire
// format, so renaming a field breaks the build on the server and the client at
// the same moment instead of only one of them.
//
// That is also why the syntax here is deliberately old. Unity 6 compiles at C# 9,
// so no `required` (C# 11), no file-scoped namespaces (C# 10) and no collection
// expressions (C# 12) - even though the server alone would accept all three.
// `#nullable enable` is per-file because Unity's default context is off.

#nullable enable

using System.Collections.Generic;

namespace Promuse.Contracts
{
    /// <summary>
    /// RFC 9457 Problem Details, as server/contracts/openapi.yaml defines them.
    ///
    /// Declared here rather than reusing Microsoft.AspNetCore.Mvc.ProblemDetails
    /// so this file stays free of ASP.NET and Unity can compile it.
    /// </summary>
    /// <param name="Title">Human-readable, and free to be reworded or localised.</param>
    /// <param name="Code">
    /// The machine-readable discriminator - see <see cref="ErrorCodes"/>. This is
    /// the field a client switches on. Title and Detail are prose and carry no
    /// promise; this one does.
    /// </param>
    /// <param name="Errors">Field name to what is wrong with it. Populated for 422.</param>
    /// <param name="TraceId">
    /// Correlates with the server log. The one piece of a 500 that is safe to show
    /// a player, and the only one worth asking them to quote.
    /// </param>
    public sealed record ApiProblem(
        string Type,
        string Title,
        int Status,
        string Code,
        string? Detail = null,
        string? Instance = null,
        IReadOnlyDictionary<string, string[]>? Errors = null,
        string? TraceId = null);

    /// <summary>
    /// Every value <see cref="ApiProblem.Code"/> can take.
    ///
    /// 客户端只认这些 / Shared rather than duplicated on each side, because a
    /// client that switches on a string the server no longer sends fails silently:
    /// it takes the default branch and tells the player nothing useful.
    /// </summary>
    public static class ErrorCodes
    {
        public const string ValidationFailed = "VALIDATION_FAILED";
        public const string InvalidCredentials = "INVALID_CREDENTIALS";
        public const string UsernameTaken = "USERNAME_TAKEN";
        public const string NotAGuest = "NOT_A_GUEST";

        /// <summary>
        /// A refresh token was presented twice. One of the two holders is a thief
        /// and the server cannot tell which, so the whole family is revoked and
        /// both are signed out. The client must treat this as final and not retry.
        /// </summary>
        public const string RefreshTokenReused = "REFRESH_TOKEN_REUSED";

        public const string RefreshTokenInvalid = "REFRESH_TOKEN_INVALID";
        public const string AccountBanned = "ACCOUNT_BANNED";
        public const string Unauthorized = "UNAUTHORIZED";

        /// <summary>
        /// The same Idempotency-Key arrived with a different body. Not a retry
        /// then, but a bug or an attack - either way the first response is not the
        /// answer to this question, so it is refused rather than replayed.
        /// </summary>
        public const string IdempotencyKeyConflict = "IDEMPOTENCY_KEY_CONFLICT";

        /// <summary>An operation that creates or consumes something arrived without an Idempotency-Key.</summary>
        public const string IdempotencyKeyRequired = "IDEMPOTENCY_KEY_REQUIRED";

        /// <summary>
        /// The Idempotency-Key is one the server cannot keep: longer than the 128 characters its
        /// record holds. Refused before anything is done, so nothing happened. A client bug rather
        /// than a passing fault - the same key is refused again however often it is sent.
        /// </summary>
        public const string IdempotencyKeyInvalid = "IDEMPOTENCY_KEY_INVALID";

        /// <summary>
        /// The state moved since the ETag was issued - another device wrote first.
        /// The client re-reads and shows the conflict; it does not merge silently.
        /// </summary>
        public const string StateConflict = "STATE_CONFLICT";

        /// <summary>A write arrived without the If-Match it requires.</summary>
        public const string PreconditionRequired = "PRECONDITION_REQUIRED";

        /// <summary>The offer is unknown or has been retired from the shop.</summary>
        public const string OfferNotFound = "OFFER_NOT_FOUND";

        /// <summary>
        /// The player cannot afford the purchase. Distinct from a validation
        /// failure: the request was perfectly well formed, the balance was not.
        /// </summary>
        public const string InsufficientFunds = "INSUFFICIENT_FUNDS";

        /// <summary>Not enough stamina to start the run.</summary>
        public const string InsufficientStamina = "INSUFFICIENT_STAMINA";

        /// <summary>The chart is unknown, or is not in rotation.</summary>
        public const string StageNotFound = "STAGE_NOT_FOUND";

        /// <summary>No such mission or reward on that board.</summary>
        public const string MissionNotFound = "MISSION_NOT_FOUND";

        /// <summary>The work is not done yet, so there are no points to take.</summary>
        public const string MissionNotComplete = "MISSION_NOT_COMPLETE";

        /// <summary>
        /// Already taken this period. Not an error the player caused - two taps
        /// on a slow connection reach here - so the client should simply refresh
        /// the board rather than say anything alarming.
        /// </summary>
        public const string AlreadyClaimed = "ALREADY_CLAIMED";

        /// <summary>Not enough claimed points for that reward threshold.</summary>
        public const string NotEnoughPoints = "NOT_ENOUGH_POINTS";

        /// <summary>The run is unknown, belongs to someone else, or is already closed.</summary>
        public const string RunNotOpen = "RUN_NOT_OPEN";

        /// <summary>A run was opened with an operator this player does not own.</summary>
        public const string CharacterNotOwned = "CHARACTER_NOT_OWNED";

        /// <summary>No such headhunting banner, or it has been retired.</summary>
        public const string BannerNotFound = "BANNER_NOT_FOUND";

        /// <summary>The banner exists but is not open right now - not yet started, or ended.</summary>
        public const string BannerClosed = "BANNER_CLOSED";

        /// <summary>No such event, or it has been switched off.</summary>
        public const string EventNotFound = "EVENT_NOT_FOUND";

        /// <summary>The event exists but is not running right now - not started, or over.</summary>
        public const string EventClosed = "EVENT_CLOSED";

        /// <summary>The player has bought as many of that event offer as it allows.</summary>
        public const string OutOfStock = "OUT_OF_STOCK";

        /// <summary>Today's check-in is taken, or every day of the event has been.</summary>
        public const string NothingToClaim = "NOTHING_TO_CLAIM";

        /// <summary>An event stage whose previous stage has not been cleared yet.</summary>
        public const string StageLocked = "STAGE_LOCKED";

        /// <summary>No correction is held for that story line.</summary>
        public const string StoryPatchNotFound = "STORY_PATCH_NOT_FOUND";

        /// <summary>No such mail in this player's box - never sent to them, expired, deleted or retracted.</summary>
        public const string MailNotFound = "MAIL_NOT_FOUND";

        /// <summary>No such notice, or it is not showing.</summary>
        public const string NoticeNotFound = "NOTICE_NOT_FOUND";

        /// <summary>No player has that id, or the account behind it is banned.</summary>
        public const string PlayerNotFound = "PLAYER_NOT_FOUND";

        /// <summary>
        /// The player has not chosen a name yet, and this would show them to other players: a run
        /// on a leaderboard, a signature, a report. The name screen comes first.
        /// </summary>
        public const string NameRequired = "NAME_REQUIRED";

        /// <summary>The player already has a name and its tag. A name is chosen once and kept.</summary>
        public const string NameAlreadySet = "NAME_ALREADY_SET";

        /// <summary>
        /// A moderator has locked this player's profile line. The detail says until when; the
        /// player state carries it as signatureLockedUntil.
        /// </summary>
        public const string SignatureLocked = "SIGNATURE_LOCKED";

        /// <summary>This player already reported that line, and a moderator has it or has seen it.</summary>
        public const string AlreadyReported = "ALREADY_REPORTED";

        /// <summary>Too many reports in the last 24 hours. Not worth retrying soon.</summary>
        public const string ReportLimitReached = "REPORT_LIMIT_REACHED";

        /// <summary>No stored result for that run.</summary>
        public const string RunNotFound = "RUN_NOT_FOUND";

        /// <summary>The run is not waiting for a decision: not flagged, not a clear, or already decided.</summary>
        public const string RunNotInReview = "RUN_NOT_IN_REVIEW";

        /// <summary>The server's replay says this run was lost, so there is no score to rank.</summary>
        public const string RunNotRankable = "RUN_NOT_RANKABLE";

        /// <summary>
        /// The operator is already at its level cap for its elite phase. More EXP would go nowhere;
        /// promotion raises the cap.
        /// </summary>
        public const string LevelCapped = "LEVEL_CAPPED";

        /// <summary>The operator is already at the highest elite phase its rarity reaches.</summary>
        public const string EliteCapped = "ELITE_CAPPED";

        /// <summary>Promotion needs the operator at its current level cap first.</summary>
        public const string BelowLevelCap = "BELOW_LEVEL_CAP";

        /// <summary>
        /// Manufacture is not open to this player yet: it opens with Manufacture Blueprint I, which
        /// the first clear of a story stage pays. The detail names the stage.
        /// </summary>
        public const string ManufactureLocked = "MANUFACTURE_LOCKED";

        /// <summary>
        /// Raising a station to the next level needs that level's blueprint in the bag. It is held,
        /// not spent; the first clear of a story stage pays it, and the detail names the stage.
        /// </summary>
        public const string BlueprintRequired = "BLUEPRINT_REQUIRED";

        /// <summary>
        /// The game is down for maintenance. Temporary by definition: a result that could not be
        /// sent is kept and sent afterwards, and the detail says what the operator wrote.
        /// </summary>
        public const string Maintenance = "MAINTENANCE";

        /// <summary>This build is older than the minimum the server accepts. Update to continue.</summary>
        public const string ClientOutdated = "CLIENT_OUTDATED";

        /// <summary>
        /// The feature behind this endpoint has been switched off by remote config. Not worth
        /// retrying in a second - it comes back when an operator turns it back on.
        /// </summary>
        public const string FeatureDisabled = "FEATURE_DISABLED";

        /// <summary>
        /// The chart the device holds is not the one the server judges by. Nothing was charged; restarting
        /// the game downloads the current content, when there is any for its build.
        /// </summary>
        public const string ContentOutdated = "CONTENT_OUTDATED";

        /// <summary>No content release by that id. An administrator's error; a device never sees it.</summary>
        public const string ContentReleaseNotFound = "CONTENT_RELEASE_NOT_FOUND";

        /// <summary>The content release has not passed the server's checks, so it cannot go live.</summary>
        public const string ContentNotSealed = "CONTENT_NOT_SEALED";

        /// <summary>The caller is signed in but is not an administrator.</summary>
        public const string Forbidden = "FORBIDDEN";

        public const string RateLimited = "RATE_LIMITED";
        public const string InternalError = "INTERNAL_ERROR";
    }
}
