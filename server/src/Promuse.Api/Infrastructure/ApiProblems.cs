using Promuse.Contracts;
using Promuse.Contracts.Players;

namespace Promuse.Api.Infrastructure;

/// <summary>
/// Builds the one error shape this API speaks.
///
/// 只有一个出口 / Every failure leaves through here, including the unhandled
/// ones - see the exception handler in Program.cs. An API that answers a
/// validation error with one shape and a crash with another forces the client
/// to parse defensively, and defensive parsing is where a client quietly starts
/// ignoring errors it does not recognise.
/// </summary>
public static class ApiProblems
{
    /// <summary>
    /// Dereferenceable in principle, stable in practice. What matters is that
    /// the URI differs per problem kind, so a client can key on it if it prefers
    /// that to <see cref="ApiProblem.Code"/>.
    /// </summary>
    private const string TypeBase = "https://api.promuse.example/problems/";

    public static ApiProblem Create(
        int status,
        string code,
        string title,
        string? detail = null,
        IReadOnlyDictionary<string, string[]>? errors = null,
        string? traceId = null) =>
        new(
            Type: TypeBase + Slug(code),
            Title: title,
            Status: status,
            Code: code,
            Detail: detail,
            Errors: errors,
            TraceId: traceId);

    public static IResult ToResult(this ApiProblem problem) =>
        Results.Json(problem, statusCode: problem.Status, contentType: "application/problem+json");

    // ------------------------------------------------------------ the catalogue
    //
    // Named constructors rather than call sites assembling strings, so that the
    // wording of an error lives in one place and a reviewer can read every way
    // this API can say no in a single screen.

    public static ApiProblem ValidationFailed(IReadOnlyDictionary<string, string[]> errors) =>
        Create(422, ErrorCodes.ValidationFailed, "Validation failed",
            "The request was well-formed but could not be accepted.", errors);

    /// <summary>
    /// 两种失败一个答案 / The same answer for an unknown username and a wrong
    /// password, deliberately. Telling them apart turns the login endpoint into
    /// a way to enumerate which accounts exist.
    /// </summary>
    public static ApiProblem InvalidCredentials() =>
        Create(401, ErrorCodes.InvalidCredentials, "Invalid credentials",
            "Incorrect username or password. Please try again.");

    public static ApiProblem UsernameTaken() =>
        Create(409, ErrorCodes.UsernameTaken, "Username already taken",
            "That username is already taken.");

    public static ApiProblem NotAGuest() =>
        Create(409, ErrorCodes.NotAGuest, "Account already has credentials",
            "This account is not a guest, so credentials cannot be attached to it.");

    public static ApiProblem RefreshTokenInvalid() =>
        Create(401, ErrorCodes.RefreshTokenInvalid, "Refresh token is not usable",
            "The refresh token is expired, revoked or unknown. Sign in again.");

    /// <summary>
    /// Final, and the client must not retry. Both holders are signed out because
    /// one of them is a thief and the server cannot tell which.
    /// </summary>
    public static ApiProblem RefreshTokenReused() =>
        Create(401, ErrorCodes.RefreshTokenReused, "Refresh token was reused",
            "This session has been ended because its refresh token was presented twice. Sign in again.");

    public static ApiProblem AccountBanned() =>
        Create(403, ErrorCodes.AccountBanned, "Account is banned",
            "This account cannot sign in.");

    public static ApiProblem Unauthorized() =>
        Create(401, ErrorCodes.Unauthorized, "Not signed in",
            "This endpoint needs a valid access token.");

    public static ApiProblem IdempotencyKeyConflict() =>
        Create(409, ErrorCodes.IdempotencyKeyConflict, "Idempotency key reused with a different request",
            "This Idempotency-Key was already used for a different request body.");

    public static ApiProblem IdempotencyKeyRequired() =>
        Create(400, ErrorCodes.IdempotencyKeyRequired, "Idempotency-Key is required",
            "This endpoint creates or consumes something, so it needs an Idempotency-Key header.");

    public static ApiProblem IdempotencyKeyInvalid(int maxLength) =>
        Create(400, ErrorCodes.IdempotencyKeyInvalid, "Idempotency-Key is too long",
            $"An Idempotency-Key may be at most {maxLength} characters - a UUID is 36. Nothing was done.");

    public static ApiProblem OfferNotFound() =>
        Create(404, ErrorCodes.OfferNotFound, "No such offer",
            "That shop offer does not exist, or is no longer being sold.");

    /// <summary>
    /// 409 rather than 422: the request was well formed and the rule it broke is
    /// about state, not shape. Retrying the identical request after earning more
    /// can succeed, which is exactly what a conflict means.
    /// </summary>
    public static ApiProblem InsufficientFunds() =>
        Create(409, ErrorCodes.InsufficientFunds, "Not enough to pay for that",
            "You do not own enough of the required item to complete this purchase.");

    public static ApiProblem StageNotFound(string stageId) =>
        Create(404, ErrorCodes.StageNotFound, "No such stage",
            $"'{stageId}' is not a chart this server knows, or it is not in rotation.");

    public static ApiProblem InsufficientStamina(int current, int required) =>
        Create(409, ErrorCodes.InsufficientStamina, "Not enough Sanity",
            $"This stage costs {required} and you have {current}.");

    public static ApiProblem MissionNotFound(string id) =>
        Create(404, ErrorCodes.MissionNotFound, "No such mission",
            $"'{id}' is not on that board, or is no longer active.");

    public static ApiProblem MissionNotComplete(int progress, int target) =>
        Create(409, ErrorCodes.MissionNotComplete, "Not finished yet",
            $"This mission is at {progress} of {target}.");

    /// <summary>
    /// 不是错, 是重复 / Not the player's mistake: two taps on a slow connection
    /// land here. The client refreshes the board rather than alarming anyone.
    /// </summary>
    public static ApiProblem AlreadyClaimed(string id) =>
        Create(409, ErrorCodes.AlreadyClaimed, "Already claimed",
            $"'{id}' has already been claimed this period.");

    public static ApiProblem NotEnoughPoints(int points, int required) =>
        Create(409, ErrorCodes.NotEnoughPoints, "Not enough points",
            $"This reward needs {required} claimed points and you have {points}.");

    public static ApiProblem CharacterNotOwned(string characterId, string because = "a run cannot be played with it") =>
        Create(409, ErrorCodes.CharacterNotOwned, "Operator not owned",
            $"'{characterId}' is not on this player's roster, so {because}.");

    public static ApiProblem BannerNotFound(string bannerId) =>
        Create(404, ErrorCodes.BannerNotFound, "No such banner",
            $"'{bannerId}' is not a headhunting banner, or it has been retired.");

    public static ApiProblem BannerClosed(bool notYetOpen) =>
        Create(409, ErrorCodes.BannerClosed, "Banner is not open",
            notYetOpen ? "This banner has not opened yet." : "This banner has ended.");

    public static ApiProblem EventNotFound(string eventId) =>
        Create(404, ErrorCodes.EventNotFound, "No such event",
            $"'{eventId}' is not an event, or it has been switched off.");

    public static ApiProblem EventClosed(bool notYetOpen) =>
        Create(409, ErrorCodes.EventClosed, "Event is not running",
            notYetOpen ? "This event has not started yet." : "This event has ended.");

    public static ApiProblem OutOfStock(string offerId, int remaining) =>
        Create(409, ErrorCodes.OutOfStock, "Sold out",
            remaining <= 0
                ? $"You have already bought all of '{offerId}' this event allows."
                : $"Only {remaining} more of '{offerId}' can be bought this event.");

    public static ApiProblem NothingToClaim(string detail) =>
        Create(409, ErrorCodes.NothingToClaim, "Nothing to claim", detail);

    public static ApiProblem StoryPatchNotFound(string storyId, string lineId) =>
        Create(404, ErrorCodes.StoryPatchNotFound, "No such correction",
            $"No correction is held for line '{lineId}' of '{storyId}'.");

    public static ApiProblem MailNotFound() =>
        Create(404, ErrorCodes.MailNotFound, "No such mail",
            "That mail is not in your box - it may have expired or been deleted.");

    public static ApiProblem NoticeNotFound() =>
        Create(404, ErrorCodes.NoticeNotFound, "No such notice", "That notice is not showing.");

    public static ApiProblem LevelCapped(int maxLevel) =>
        Create(409, ErrorCodes.LevelCapped, "Already at the level cap",
            $"The operator is at level {maxLevel}, the cap for its elite phase.");

    public static ApiProblem EliteCapped(int maxElite) =>
        Create(409, ErrorCodes.EliteCapped, "Already at the highest elite phase",
            $"Elite {maxElite} is as far as this operator's rarity goes.");

    public static ApiProblem BelowLevelCap(int level, int maxLevel) =>
        Create(409, ErrorCodes.BelowLevelCap, "Not at the level cap yet",
            $"The operator is level {level}; promotion needs level {maxLevel}.");

    public static ApiProblem ManufactureLocked(string stageCode) =>
        Create(409, ErrorCodes.ManufactureLocked, "Manufacture is locked",
            $"Clear stage {stageCode} to unlock Manufacture.");

    public static ApiProblem BlueprintRequired(int level, string stageCode) =>
        Create(409, ErrorCodes.BlueprintRequired, "Blueprint needed",
            $"Raising a station to level {level} needs the blueprint that clearing stage {stageCode} gives.");

    public static ApiProblem StationLevelCapped(int maxLevel) =>
        Create(409, ErrorCodes.LevelCapped, "Already at the highest level",
            $"The station is at level {maxLevel}, the highest there is.");

    /// <summary>
    /// 412 like every other "moved on": the screen that asked is behind - the station was raised
    /// on another device - so it reloads rather than raising the station a second time.
    /// </summary>
    public static ApiProblem StationMovedOn(int level) =>
        Create(412, ErrorCodes.StateConflict, "Station has moved on",
            $"The station is at level {level} now. Reload Manufacture and try again.");

    public static ApiProblem PlayerNotFound() =>
        Create(404, ErrorCodes.PlayerNotFound, "No such player", "There is no player with that id.");

    public static ApiProblem NameRequired() =>
        Create(409, ErrorCodes.NameRequired, "Choose a name first",
            "Choose your name in the game before playing with others.");

    public static ApiProblem NameAlreadySet() =>
        Create(409, ErrorCodes.NameAlreadySet, "Name already chosen",
            "Your name has already been chosen, and it cannot be changed.");

    public static ApiProblem AlreadyReported() =>
        Create(409, ErrorCodes.AlreadyReported, "Already reported",
            "You have already reported this signature. A moderator will look at it.");

    public static ApiProblem ReportLimitReached(int perDay) =>
        Create(429, ErrorCodes.ReportLimitReached, "Too many reports",
            $"You can send {perDay} reports a day. Please try again tomorrow.");

    public static ApiProblem RunNotFound() =>
        Create(404, ErrorCodes.RunNotFound, "No such run", "No result is stored for that run.");

    public static ApiProblem RunNotInReview(string why) =>
        Create(409, ErrorCodes.RunNotInReview, "Not waiting for a decision", why);

    public static ApiProblem RunNotRankable() =>
        Create(409, ErrorCodes.RunNotRankable, "Nothing to rank",
            "The server's replay of this run's input loses it, so it has no score to rank. Reject it instead.");

    public static ApiProblem SignatureLocked(DateTimeOffset until) =>
        Create(409, ErrorCodes.SignatureLocked, "Signature locked",
            SignatureLock.IsPermanent(until)
                ? "A moderator has locked your profile signature."
                : $"A moderator has locked your profile signature until {until.UtcDateTime:yyyy-MM-dd HH:mm} UTC.");

    public static ApiProblem StageLocked(string previousStageId) =>
        Create(409, ErrorCodes.StageLocked, "Stage is locked",
            $"Clear the stage before it ('{previousStageId}') to unlock this one.");

    public static ApiProblem Maintenance(string? message, DateTimeOffset? endsAt) =>
        Create(503, ErrorCodes.Maintenance, "Under maintenance",
            !string.IsNullOrWhiteSpace(message)
                ? message
                : endsAt is { } end
                    ? $"The game is under maintenance until {end.UtcDateTime:yyyy-MM-dd HH:mm} UTC."
                    : "The game is under maintenance. Please try again later.");

    public static ApiProblem ClientOutdated(string minimum) =>
        Create(426, ErrorCodes.ClientOutdated, "Update required",
            $"This version of the game is no longer supported. Please update to {minimum} or later.");

    public static ApiProblem FeatureDisabled(string feature) =>
        Create(503, ErrorCodes.FeatureDisabled, "Temporarily unavailable",
            $"{feature} is temporarily unavailable. Please try again later.");

    public static ApiProblem ConfigConflict(int currentVersion) =>
        Create(412, ErrorCodes.StateConflict, "Config has moved on",
            $"Someone saved the config first; it is now at version {currentVersion}. Reload it and make the change again.");

    public static ApiProblem ContentOutdated() =>
        Create(409, ErrorCodes.ContentOutdated, "Game data is out of date",
            "This song has been updated. Restart the game to download the update, or try again later.");

    public static ApiProblem ContentReleaseNotFound() =>
        Create(404, ErrorCodes.ContentReleaseNotFound, "No such content release", "That release has not been registered here.");

    public static ApiProblem ContentNotSealed() =>
        Create(409, ErrorCodes.ContentNotSealed, "Release is not sealed",
            "Seal the release first: that is when the server checks its files, charts and operators.");

    public static ApiProblem ContentConflict(int currentVersion) =>
        Create(412, ErrorCodes.StateConflict, "Content has moved on",
            $"Someone changed the live content first; it is now at version {currentVersion}. Reload and decide again.");

    public static ApiProblem Forbidden() =>
        Create(403, ErrorCodes.Forbidden, "Not allowed",
            "This needs an administrator account.");

    public static ApiProblem RunNotOpen() =>
        Create(409, ErrorCodes.RunNotOpen, "No such open run",
            "That run is unknown, belongs to someone else, or has already been closed.");

    public static ApiProblem StateConflict(int currentVersion) =>
        Create(412, ErrorCodes.StateConflict, "State has moved on",
            $"Another device wrote first. Re-read the player state and try again; it is now at version {currentVersion}.");

    public static ApiProblem PreconditionRequired() =>
        Create(428, ErrorCodes.PreconditionRequired, "If-Match is required",
            "This write needs the ETag from the last read, so two devices cannot overwrite one another.");

    public static ApiProblem RateLimited() =>
        Create(429, ErrorCodes.RateLimited, "Too many requests",
            "Slow down and retry after the interval in the Retry-After header.");

    public static ApiProblem Internal(string traceId) =>
        Create(500, ErrorCodes.InternalError, "Something went wrong",
            "The request could not be completed. Quote the trace id if you report this.",
            traceId: traceId);

    private static string Slug(string code) => code.Replace('_', '-').ToLowerInvariant();
}
