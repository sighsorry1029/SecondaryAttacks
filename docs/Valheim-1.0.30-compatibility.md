# Valheim 1.0.30 점검 — 2026-11-26

사용자 제공 로그의 `Expected 9 visibility writes for KeyHints.m_combatHints, found 0`는 CaptainValheim의 `KeyHintsUpdateShieldOnlyPatch`에서 발생했다. SecondaryAttacks의 `Awake → PatchAll`은 같은 대상에 postfix를 추가하면서 기존 transpiler를 재실행한 위치다. SecondaryAttacks의 키 안내 패치는 transpiler가 아니다.

## 원인과 범위

1.0.30의 `KeyHints.UpdateHints`는 직접 수행하던 전투 안내 그룹의 `SetActive` 호출을 `DisableAll()` / `DisableAllExcept(GameObject)`로 옮겼다. 따라서 구 CaptainValheim의 직접 쓰기 9개 검사가 원본 코드에서도 실패한다. SecondaryAttacks 코드에서 예외를 숨기거나 해당 모드의 초기화를 생략할 문제가 아니다.

SecondaryAttacks의 기존 작업 트리 변경을 보존한 상태에서 다음 항목을 대조했다.

- SA의 키 안내 postfix는 제거된 `m_buildMenuHintsKB/GP`를 사용하지 않는다.
- SoftReference 이름/Instantiate, BuildUi 수명주기, 지형·자연 스폰, 변경된 ZDO 컬렉션·회전 직렬화 API에 해당하는 직접 사용은 확인되지 않았다. SubSummon의 `ZDOExtraData.GetAllZDOIDsWithHash` 계약은 유지된다.
- 최종 병합 DLL에는 게임에서 제거된 `System.Memory`, `System.IO.Hashing`, `System.Runtime.CompilerServices.Unsafe`의 외부 참조가 없다.
- manifest의 BepInEx 의존성은 이미 `denikson-BepInExPack_Valheim-5.4.2360`이다. 모드 버전 및 Release 패키지는 변경하지 않았다.

이 점검에서는 SA 생산 코드에 추가로 필요한 1.0.30 API 수정은 발견하지 못했다. 별도 CaptainValheim 프로젝트에서 원인 패치를 다룬다.

## 입력과 접근 제한

전역 `references/valheim/comparisons/1.0.21--1.0.30-windows-x64/`의 가이드·역할별 원본 diff와 검증된 스냅샷을 재사용했다.

| 역할 | Steam build | 원본 assembly_valheim.dll SHA-256 |
| --- | --- | --- |
| client | 26870846 | `9B7EEDA2705790B33BB66DD0F092D65EB24F73333B061648A186BD687F534CA4` |
| dedicated server | 26870897 | `4299A2E2C22CBDBE52C1985E20319CB6F7C602945EDCC703AC48E4C153BA2373` |

설치 클라이언트 원본 해시는 위 보관본과 일치했다. 분석과 호환성 검사에는 publicize하지 않은 원본을 사용했다. **SA의 기존 컴파일 구성은 별개**로 `build/GameReferences.targets`가 원본 세 DLL에서 `obj` 내부 publicized 참조를 생성한다. 이 구성을 이번 작업에서 일괄 변경하지 않았다. 정적 검사에 나오는 비공개 직접 참조 65개와 기존 접근 지원 특성은 실제 Unity/Mono 접근 안전을 보증하지 않는다.

## 변경과 검증

`tests/GameCompatibility/Verify-Compatibility.ps1`이 Harmony의 `MethodType.Enumerator` 인자를 빈 인자 목록으로 오인하던 부분을 고쳤다. 이제 원본 iterator factory, 생성하는 state machine, 실제 `Boolean MoveNext()`를 검사한다. 기존 별도 작업의 ZDOID reflection 검사는 보존했다.

- `dotnet build SecondaryAttacks.csproj -c Debug -p:DeployToGame=true`: 경고 0, 오류 0. 기존 ServerSync 준비 및 ILRepack 완료 후 로컬 plugins DLL 자동 갱신.
- 최종 DLL과 `C:/Program Files (x86)/Steam/steamapps/common/Valheim/BepInEx/plugins/SecondaryAttacks.dll` SHA-256 일치: `2D74C1BF157A8019EB2579356F48168D5AACA20AAC32F2A080AEF04D54DEE658`.
- client/server 각각 **직접 참조 1,108개, Harmony 대상 91개, 간접 계약 39개** 통과. 이전 검사기의 90개 결과는 iterator 실행 대상을 누락한 수치다.
- 일반 메서드를 Enumerator 대상으로 표시한 임시 잘못된 DLL은 검사기가 거부했다. 생산 DLL이나 게임 원본을 변조하지 않았다.
- `tests/SubSummon`은 각 역할에서 경계 대역을 쓰는 생산 로직 43개 검사와 최종 DLL transpiler의 원본 IL 변환, 잘못된 IL 7종 거부를 통과했다.
- 실행 로그와 역할별 JSON 보고서는 `bin/Debug/validation-1.0.30/`에 보관했다.

실제 게임 시작, 화면 표시, 호스트/원격 클라이언트/데디케이트 접속 및 저장·재접속은 실행하지 않았다. 위 결과는 원본 메타데이터·격리된 패치/로직 검사이며 게임 실행 검증과 구분한다.
