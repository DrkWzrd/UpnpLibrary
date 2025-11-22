using System.ComponentModel;

namespace UpnpLibrary.Uda.Common.Error;

public enum BasicUpnpErrorCodes
{
    [Description("No action by that name at this service.")]
    InvalidAction = 401,

    [Description("Could be any one of the following: not enough in args, too many in args, no in arg by that name, one or more in args are of the wrong data type.")]
    InvalidArgs = 402,

    [Description("(This code has been deprecated.)")]
    DoNotUse = 403,

    [Description("No state variable by that name at this service.")]
    InvalidVar = 404,

    [Description("May be returned in current state of service prevents invoking that action.")]
    ActionFailed = 501,

    [Description("The argument value is invalid")]
    ArgumentValueInvalid = 600,

    [Description("The argument value is less than the minimum or more than the maximum value of the allowedValueRange, or is not in the allowedValueList.")]
    ArgumentValueOutOfRange = 601,

    [Description("The requested action is optional and is not implemented by the device.")]
    OptionalActionNotImplemented = 602,

    [Description("This device does not have sufficient memory available to complete the action. This may be a temporary condition; try again later and it may succeed if memory is available.")]
    OutOfMemory = 603,

    [Description("The device has encountered an error condition which it cannot resolve itself and required human intervention such as a reset or power cycle. See the device display or documentation for further guidance.")]
    HumanInterventionRequired = 604,

    [Description("A string argument is too long for the device to handle properly.")]
    StringArgumentTooLong = 605,

    [Description("The action requested requires authorization and sender was not authorized.")]
    ActionNotAuthorized = 606,

    [Description("The sender's signature failed to verify.")]
    SignatureFailure = 607,

    [Description("The action requested requires a digital signature and there was none provided.")]
    SignatureMissing = 608,

    [Description("This action requires confidentiality but he action was not delivered encrypted.")]
    NotEncrypted = 609,

    [Description("The <sequence> provided was not valid")]
    InvalidSequence = 610,

    [Description("The controlURL within the <freshness> element does not match the controlURL of the action actually invoked (or the controlURL in the HTTP header).")]
    InvalidControlURL = 611,

    [Description("The session key reference is to a non-existent session. This could be because the device has expired a session, in which case the control point needs to open a new one.")]
    NoSuchSession = 612,
}
