namespace ArchiveForgeExtractor.SevenZip.Interop;

internal enum ArchivePropertyId : uint
{
    Name = 0,
    ClassId = 1,
    Extension = 2,
    AdditionalExtension = 3,
    Update = 4,
    KeepName = 5,
    StartSignature = 6,
    FinishSignature = 7,
    Associate = 8
}

internal enum ItemPropertyId : uint
{
    NoProperty = 0,
    HandlerItemIndex = 2,
    Path = 3,
    Name = 4,
    Extension = 5,
    IsFolder = 6,
    Size = 7,
    PackedSize = 8,
    Attributes = 9,
    CreationTime = 10,
    LastAccessTime = 11,
    LastWriteTime = 12,
    Solid = 13,
    Commented = 14,
    Encrypted = 15,
    SplitBefore = 16,
    SplitAfter = 17,
    DictionarySize = 18,
    Crc = 19,
    Type = 20,
    IsAnti = 21,
    Method = 22,
    HostOperatingSystem = 23,
    FileSystem = 24,
    User = 25,
    Group = 26,
    Block = 27,
    Comment = 28,
    Position = 29,
    Prefix = 30
}

internal enum NativeAskMode : int
{
    Extract = 0,
    Test = 1,
    Skip = 2
}

internal enum NativeOperationResult : int
{
    Ok = 0,
    UnsupportedMethod = 1,
    DataError = 2,
    CrcError = 3,
    Unavailable = 4,
    UnexpectedEnd = 5,
    DataAfterEnd = 6,
    IsNotArchive = 7,
    HeadersError = 8,
    WrongPassword = 9
}

