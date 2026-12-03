using Halisaha.Domain.Common;

namespace Halisaha.Application.Errors;

/// <summary>Yoklama okuma hataları (G3).</summary>
public static class AttendanceErrors
{
    /// <summary>Kadroda olmayan biri yoklamayı göremez (403): kim kimin "gelmedi" kaydını görür sorusunun cevabı.</summary>
    public static DomainException NotParticipant() =>
        DomainException.Forbidden("attendance.not_participant", "Only the organizer and the players of this match can see its attendance.");
}
