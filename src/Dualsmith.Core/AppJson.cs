// SPDX-FileCopyrightText: 2026 Pavlo Dubrova (Cubbins) <pashadubrova@gmail.com>
// SPDX-License-Identifier: GPL-3.0-only

using System.Text.Json.Serialization;
using Dualsmith.Core.Calibration;
using Dualsmith.Core.History;
using Dualsmith.Core.Settings;

namespace Dualsmith.Core;

/// <summary>Source-generated JSON metadata, required because Native AOT has no reflection.</summary>
[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true)]
[JsonSerializable(typeof(AppSettings))]
[JsonSerializable(typeof(ProfileSettings))]
[JsonSerializable(typeof(SettingsFile))]
[JsonSerializable(typeof(ProfileFile))]
[JsonSerializable(typeof(List<CalibrationBackup>))]
[JsonSerializable(typeof(CalibrationBackup))]
[JsonSerializable(typeof(SoftwareCalibration))]
[JsonSerializable(typeof(PublishedRelease))]
[JsonSerializable(typeof(PublishedRelease[]))]
[JsonSerializable(typeof(Dictionary<string, string>))]
[JsonSerializable(typeof(Dictionary<string, PadHistory>))]
internal sealed partial class AppJson : JsonSerializerContext;
