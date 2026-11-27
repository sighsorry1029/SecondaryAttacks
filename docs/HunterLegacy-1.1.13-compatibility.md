# Hunter Legacy 추적 정리 호환 보완 — 2026-11-27

## 문제와 적용 범위

제공된 서버 로그는 Valheim 1.0.31, SecondaryAttacks 1.2.24, Hunter Legacy 1.1.13을 기록한다. 기존 SA는 Hunter의 기본 공격 보호와 별개로, 준비용 공격 복제본 추적 정리를 **1.1.4 버전에만 허용**했다. 따라서 1.1.13에서 `Unreviewed Hunter Legacy version` 경고가 발생했다. 이는 공격/탄약 기능의 실패를 확인한 로그가 아니다.

제공한 원본 Hunter DLL의 SHA-256은 `9AC2FFE20C1D94595063485B37D7C8028C886A0F200CE35ADDE68DCA3744D3A1`, 플러그인 GUID는 `Dreanegade.Hunter_Legacy`다. 원본을 publicize하지 않고 메타데이터와 관련 본문을 확인했다.

- `AmmoUsageOverride.CloneSources`는 private static readonly `Dictionary<Attack, Attack>`이다.
- Clone postfix는 복제본을 키로 원본 공격을 기록한다.
- Start prefix는 런타임 복제본의 원본과 무기의 primary/secondary 템플릿을 동일성으로 비교하고, 해당 런타임 항목을 소비한다.
- Stop postfix는 해당 공격의 추적 항목을 제거한다. 실행되지 않는 SA 준비용 복제본에는 이 경로가 실행되지 않아 별도 정리가 필요하다.

Hunter 무기의 입력·공격·탄약 처리는 계속 Hunter가 담당하며 SA의 자동 프리셋 및 명시적 YAML 덮어쓰기는 제외한다. 손목 석궁 보호도 유지한다. Hunter Technique와 SA 투사체 프리셋의 연동은 추가하지 않는다.

## 구현

`HunterLegacyTrackingContract`는 어댑터 초기화 시 관련 필드의 타입/접근 제한, callback의 시그니처와 Harmony 인자 바인딩, Clone/Stop 본문 및 Start의 추적 부분을 검사한다. 관련 분기와 값 흐름을 보존하면서 NOP·짧은/긴 명령·바이트 분기 offset·지역 변수 번호를 정규화한다. 같은 추적 사전을 추가로 사용하는 코드가 발견되면 정리를 허용하지 않는다.

버전·전체 DLL SHA·MVID·metadata token은 실행 허용 조건이 아니다. 무관한 버전/MVID 변경과 추적 외부의 탄약 규칙/로그 변경은 같은 추적 계약을 유지하면 허용한다. 이 검사는 검토한 **관련 코드 형태**를 확인하는 것이며, 임의의 다른 구현이 의미상 같음을 증명하지 않는다. 다른 형태는 재검토가 필요하다.

구조 검사는 초기화 시 캐시하지만, 실제 Clone/Start/Stop callback의 Harmony owner·종류·중복 여부와 callback 자체의 추가 패치는 매 준비/정리 경계에서 재확인한다. 지연 등록과 해제 후 재등록을 인식하며 구조 검사를 매 프레임 반복하지 않는다. 실행 중 DLL 교체는 지원하지 않는다.

등록이 누락되거나 계약이 맞지 않으면 정리 기능만 중단한다. Hunter 무기 보호와 나머지 SA 기능은 유지하며 다른 모드의 패치나 사전을 일괄 해제/삭제하지 않는다. 정리는 SA가 방금 만든 복제본의 값이 해당 원본과 동일한 경우에만 수행한다. 이후 등록이 복구돼도 과거 항목을 일괄 정리하지 않는다.

## 검증과 빌드

- 기존 `NativeSecondaryCompatibility` 20개 시나리오 통과. Hunter 1.1.13/다른 버전 라벨, 선택적 플러그인 부재, 계약 부재, 무기 보호, 반복 적용, 관련 없는 매핑 보존, 지연 등록/해제/복구 등을 검사했다. 이 도구의 Unity·플러그인·계약 경계는 대역이다.
- 원본 Hunter와 최종 병합 SA DLL의 정적 계약 검사 17개 통과. SHA와 버전은 재현 정보로 출력한다.
- 최종 병합 DLL의 현재 설치 원본 게임 대상 정적 검사: 직접 참조 1,108개, Harmony 대상 91개, 간접 계약 39개 통과.
- 최종 병합 DLL의 실제 검사기를 원본 Hunter DLL·게임 Mono에서 실행한 검사 43개 통과. 버전/MVID가 달라진 임시 사본 허용 2개와 매핑 방향·Start 비교·Stop 제거 키를 바꾼 사본 거부 3개도 통과했다. [별도 실행 도구](../tests/HunterTrackingContract/README.md)에 재현 방법과 범위를 기록한다.
- Debug 빌드 `dotnet build SecondaryAttacks.csproj -c Debug -p:DeployToGame=true`: 경고 0, 오류 0. 최종 ILRepack 산출물이 기본 Steam 게임 `BepInEx/plugins/SecondaryAttacks.dll`로 자동 복사됐다.
- 빌드/복사본 SHA-256: `C48304D9A025FF1B9B4CC851B9043BD04E7B0918DBD31536BACDEF77AAE85DAC`.

버전 1.2.24와 manifest의 BepInEx 패키지 5.4.2360을 유지했다. Release ZIP 생성·게시·Gale 프로필 및 서버 DLL 교체는 수행하지 않았다. 기존 프로젝트의 obj 내부 publicized 컴파일 참조 구성은 보존했고, 원본 분석/검사는 그 컴파일 사본과 구분했다. 격리 Mono 검사는 사용하지 않는 애니메이션 ID를 위한 Animator 해시만 대체했다. 원본 Hunter Start callback 직접 실행은 Unity 네이티브 초기화가 필요해 제외했으며, 해당 IL/등록 검사와 구분한다. 실제 게임의 공격·탄약·HUD·멀티플레이는 실행하지 않았다.
