using Microsoft.AspNetCore.Identity;

namespace DevPlan.Api.Auth;

/// <summary>Сообщения Identity по-русски: их видит пользователь и администратор.</summary>
internal sealed class RussianIdentityErrorDescriber : IdentityErrorDescriber
{
    public override IdentityError DefaultError() =>
        Error(nameof(DefaultError), "Не удалось выполнить операцию.");

    public override IdentityError ConcurrencyFailure() =>
        Error(nameof(ConcurrencyFailure), "Данные пользователя изменились. Обновите страницу и повторите.");

    public override IdentityError PasswordMismatch() =>
        Error(nameof(PasswordMismatch), "Неверный пароль.");

    public override IdentityError InvalidToken() =>
        Error(nameof(InvalidToken), "Неверный код.");

    public override IdentityError RecoveryCodeRedemptionFailed() =>
        Error(nameof(RecoveryCodeRedemptionFailed), "Неверный код восстановления.");

    public override IdentityError InvalidUserName(string? userName) =>
        Error(nameof(InvalidUserName), $"Логин «{userName}» недопустим: только латинские буквы, цифры, точка, дефис и подчёркивание.");

    public override IdentityError DuplicateUserName(string userName) =>
        Error(nameof(DuplicateUserName), $"Логин «{userName}» уже занят.");

    public override IdentityError PasswordTooShort(int length) =>
        Error(nameof(PasswordTooShort), $"Пароль должен быть не короче {length} символов.");

    public override IdentityError PasswordRequiresUniqueChars(int uniqueChars) =>
        Error(nameof(PasswordRequiresUniqueChars), $"В пароле должно быть не меньше {uniqueChars} разных символов.");

    public override IdentityError UserAlreadyInRole(string role) =>
        Error(nameof(UserAlreadyInRole), "У пользователя уже есть эта роль.");

    public override IdentityError UserNotInRole(string role) =>
        Error(nameof(UserNotInRole), "У пользователя нет этой роли.");

    public override IdentityError UserLockoutNotEnabled() =>
        Error(nameof(UserLockoutNotEnabled), "Для пользователя не включена блокировка.");

    private static IdentityError Error(string code, string description) => new() { Code = code, Description = description };
}
