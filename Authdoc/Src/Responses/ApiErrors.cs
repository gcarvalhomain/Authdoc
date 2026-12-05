namespace Authdoc.Responses;

public static class ApiErrors
{
    // Validation (400)
    public static readonly ErrorResponse InvalidRequest = new() { Code = "INVALID_REQUEST", Message = "The request could not be read. Check its body and parameters" };
    public static readonly ErrorResponse NameRequired = new() { Code = "NAME_REQUIRED", Message = "Name is required" };
    public static readonly ErrorResponse NameTooLong = new() { Code = "NAME_TOO_LONG", Message = "Name must have at most 100 characters" };
    public static readonly ErrorResponse EmailRequired = new() { Code = "EMAIL_REQUIRED", Message = "Email is required" };
    public static readonly ErrorResponse EmailInvalid = new() { Code = "EMAIL_INVALID", Message = "Email is invalid" };
    public static readonly ErrorResponse PasswordRequired = new() { Code = "PASSWORD_REQUIRED", Message = "Password is required" };
    public static readonly ErrorResponse PasswordTooShort = new() { Code = "PASSWORD_TOO_SHORT", Message = "Password must be at least 8 characters long" };
    public static readonly ErrorResponse PasswordTooLong = new() { Code = "PASSWORD_TOO_LONG", Message = "Password must have at most 128 characters" };
    public static readonly ErrorResponse PasswordsDoNotMatch = new() { Code = "PASSWORDS_DO_NOT_MATCH", Message = "Passwords do not match" };
    public static readonly ErrorResponse RoleInvalid = new() { Code = "ROLE_INVALID", Message = "Role must be Admin or User" };
    public static readonly ErrorResponse CannotChangeOwnRole = new() { Code = "CANNOT_CHANGE_OWN_ROLE", Message = "You cannot change your own role" };
    public static readonly ErrorResponse CurrentPasswordRequired = new() { Code = "CURRENT_PASSWORD_REQUIRED", Message = "Current password is required" };
    public static readonly ErrorResponse CurrentPasswordIncorrect = new() { Code = "CURRENT_PASSWORD_INCORRECT", Message = "Current password is incorrect" };
    public static readonly ErrorResponse NewPasswordSameAsCurrent = new() { Code = "NEW_PASSWORD_SAME_AS_CURRENT", Message = "New password must be different from the current password" };
    public static readonly ErrorResponse PasswordAlreadySet = new() { Code = "PASSWORD_ALREADY_SET", Message = "This account already has a password. Use change password instead" };
    public static readonly ErrorResponse PasswordNotSet = new() { Code = "PASSWORD_NOT_SET", Message = "This account has no password yet. Use set password instead" };
    public static readonly ErrorResponse ConfirmationEmailIncorrect = new() { Code = "CONFIRMATION_EMAIL_INCORRECT", Message = "Type the email of your account to confirm" };
    public static readonly ErrorResponse MicrosoftResultInvalid = new() { Code = "MICROSOFT_RESULT_INVALID", Message = "This Microsoft sign-in is unknown, already used or expired. Sign in with Microsoft again" };
    public static readonly ErrorResponse RefreshTokenRequired = new() { Code = "REFRESH_TOKEN_REQUIRED", Message = "Refresh token is required" };
    public static readonly ErrorResponse PageInvalid = new() { Code = "PAGE_INVALID", Message = "Page must be 1 or greater" };
    public static readonly ErrorResponse PageSizeInvalid = new() { Code = "PAGE_SIZE_INVALID", Message = "Page size must be between 1 and 100" };
    public static readonly ErrorResponse SearchTooLong = new() { Code = "SEARCH_TOO_LONG", Message = "Search must have at most 100 characters" };
    public static readonly ErrorResponse SortInvalid = new() { Code = "SORT_INVALID", Message = "Sort must be created, newest, name or expiry" };
    public static readonly ErrorResponse StatusInvalid = new() { Code = "STATUS_INVALID", Message = "Status must be Valid, ExpiringSoon or Expired" };
    public static readonly ErrorResponse CannotDeleteOwnUser = new() { Code = "CANNOT_DELETE_OWN_USER", Message = "You cannot delete your own user" };
    public static readonly ErrorResponse CountryRequired = new() { Code = "COUNTRY_REQUIRED", Message = "Country is required" };
    public static readonly ErrorResponse CountryInvalid = new() { Code = "COUNTRY_INVALID", Message = "Country must be BR, PT or ES" };
    public static readonly ErrorResponse TypeRequired = new() { Code = "TYPE_REQUIRED", Message = "Type is required" };
    public static readonly ErrorResponse TypeInvalid = new() { Code = "TYPE_INVALID", Message = "Type is not a document type of this country" };
    public static readonly ErrorResponse NumberRequired = new() { Code = "NUMBER_REQUIRED", Message = "Number is required" };
    public static readonly ErrorResponse NumberTooLong = new() { Code = "NUMBER_TOO_LONG", Message = "Number must have at most 50 characters" };
    public static readonly ErrorResponse NumberInvalid = new() { Code = "NUMBER_INVALID", Message = "Number does not match the format of this document type" };
    public static readonly ErrorResponse DescriptionTooLong = new() { Code = "DESCRIPTION_TOO_LONG", Message = "Description must have at most 500 characters" };
    public static readonly ErrorResponse IssuedAtRequired = new() { Code = "ISSUED_AT_REQUIRED", Message = "Issue date is required" };
    public static readonly ErrorResponse IssuedAtInFuture = new() { Code = "ISSUED_AT_IN_FUTURE", Message = "Issue date cannot be in the future" };
    public static readonly ErrorResponse ExpiresAtBeforeIssuedAt = new() { Code = "EXPIRES_AT_BEFORE_ISSUED_AT", Message = "Expiry date must be after the issue date" };
    public static readonly ErrorResponse FileRequired = new() { Code = "FILE_REQUIRED", Message = "A file is required in the 'file' field of a multipart/form-data body" };
    public static readonly ErrorResponse FileTooLarge = new() { Code = "FILE_TOO_LARGE", Message = "File must have at most 10 MB" };
    public static readonly ErrorResponse FileTypeInvalid = new() { Code = "FILE_TYPE_INVALID", Message = "File must be a PDF, JPEG or PNG" };

    // Authentication (401)
    public static readonly ErrorResponse InvalidCredentials = new() { Code = "INVALID_CREDENTIALS", Message = "Email or password is incorrect" };
    public static readonly ErrorResponse InvalidRefreshToken = new() { Code = "INVALID_REFRESH_TOKEN", Message = "Refresh token is invalid, expired or revoked" };
    public static readonly ErrorResponse Unauthorized = new() { Code = "UNAUTHORIZED", Message = "A valid token is required" };

    // Authorization (403)
    public static readonly ErrorResponse Forbidden = new() { Code = "FORBIDDEN", Message = "You do not have permission to access this resource" };

    // Not found (404)
    public static readonly ErrorResponse UserNotFound = new() { Code = "USER_NOT_FOUND", Message = "User not found" };
    public static readonly ErrorResponse DocumentNotFound = new() { Code = "DOCUMENT_NOT_FOUND", Message = "Document not found" };
    public static readonly ErrorResponse FileNotFound = new() { Code = "FILE_NOT_FOUND", Message = "This document has no file" };

    // Conflict (409)
    public static readonly ErrorResponse EmailAlreadyInUse = new() { Code = "EMAIL_ALREADY_IN_USE", Message = "Email is already in use" };
    public static readonly ErrorResponse LastAdmin = new() { Code = "LAST_ADMIN", Message = "Cannot remove the last admin" };
    public static readonly ErrorResponse AccountLinkRequired = new() { Code = "ACCOUNT_LINK_REQUIRED", Message = "An account already uses this email. Enter its password once to connect Microsoft" };
    public static readonly ErrorResponse MicrosoftAlreadyLinked = new() { Code = "MICROSOFT_ALREADY_LINKED", Message = "This account is already connected to another Microsoft account" };

    // Too many requests (429)
    public static readonly ErrorResponse TooManyRequests = new() { Code = "TOO_MANY_REQUESTS", Message = "Too many requests" };

    // Server error (500)
    public static readonly ErrorResponse InternalError = new() { Code = "INTERNAL_ERROR", Message = "An unexpected error occurred" };
}
