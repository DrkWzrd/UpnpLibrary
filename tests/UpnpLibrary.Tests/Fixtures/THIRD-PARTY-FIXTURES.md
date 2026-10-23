# Third-Party Test Fixtures

These files are real-world UPnP/UDA documents collected from open-source UPnP
projects. They are used as conformance fixtures for the parsers in `UpnpLibrary`.

## Sources

| Folder | Source | License |
| --- | --- | --- |
| `description/`, `scpd/`, `soap/`, `event/` | [StevenLooman/async_upnp_client](https://github.com/StevenLooman/async_upnp_client) — `tests/fixtures/` (DMR/DMS/IGD/OpenHome Media/Simple UPnP Server test devices) | MIT |
| `ssdp/` | [codingjoe/ssdp](https://github.com/codingjoe/ssdp) (pyssdp) — `tests/fixtures.py` (real Yeelight bulb SSDP NOTIFY/RESPONSE captures) | MIT |

## Notes

- `description/descriptor_empty.xml` is intentionally empty (0 bytes).
- The `*_bad_namespace.xml`, `*_bad_root_tag.xml`, `*_missing_state_table.xml`,
  `device_incomplete.xml` and `device_with_empty_descriptor.xml` files are
  deliberately malformed; the corresponding tests document how the library
  behaves on them (the library is namespace-agnostic and lenient about the
  SCPD root tag, but rejects arguments without `relatedStateVariable`).
- `ssdp/*.txt` are raw wire captures with CRLF line endings, no trailing
  blank line (as received on the wire).
