// Brauzer: Google IMA SDK aizstājējs – reklāmu nav, atskaņotājs uzreiz rāda video (bez bezgalīgas ielādes)
(function(){'use strict';var W=window;if(W.google&&W.google.ima&&W.google.ima.__bz)return;
function E(){this._l={}}E.prototype.addEventListener=function(t,f){(this._l[t]=this._l[t]||[]).push(f)};E.prototype.removeEventListener=function(t,f){var a=this._l[t];if(a){var i=a.indexOf(f);if(i>=0)a.splice(i,1)}};
E.prototype._fire=function(t,ev){(this._l[t]||[]).slice().forEach(function(f){try{typeof f==='function'?f(ev):f.handleEvent(ev)}catch(e){}})};
function noop(){}
function AdError(m){this.m=m||'No ads'}AdError.prototype={getErrorCode:function(){return 1009},getVastErrorCode:function(){return 303},getMessage:function(){return this.m},getType:function(){return'adLoadError'},getInnerError:function(){return null},toString:function(){return'AdError 1009: '+this.m}};
AdError.ErrorCode={VAST_EMPTY_RESPONSE:1009,UNKNOWN_ERROR:900,FAILED_TO_REQUEST_ADS:1005};AdError.Type={AD_LOAD:'adLoadError',AD_PLAY:'adPlayError'};
function AdErrorEvent(ctx){this.type='adError';this.ctx=ctx;this.e=new AdError()}AdErrorEvent.prototype={getError:function(){return this.e},getUserRequestContext:function(){return this.ctx||{}}};AdErrorEvent.Type={AD_ERROR:'adError'};
function AdsLoader(){E.call(this);this.s=new ImaSdkSettings()}AdsLoader.prototype=Object.create(E.prototype);
AdsLoader.prototype.requestAds=function(r,ctx){var self=this;setTimeout(function(){self._fire('adError',new AdErrorEvent(ctx))},0)};
AdsLoader.prototype.contentComplete=noop;AdsLoader.prototype.destroy=noop;AdsLoader.prototype.getSettings=function(){return this.s};AdsLoader.prototype.getVersion=function(){return'3.600.0'};
function ImaSdkSettings(){}['setAutoPlayAdBreaks','setCompanionBackfill','setDisableCustomPlaybackForIOS10Plus','setFeatureFlags','setLocale','setNumRedirects','setPlayerType','setPlayerVersion','setPpid','setSessionId','setVpaidAllowed','setVpaidMode','setCookiesEnabled'].forEach(function(n){ImaSdkSettings.prototype[n]=noop});
ImaSdkSettings.prototype.getLocale=function(){return'en'};ImaSdkSettings.prototype.isCookiesEnabled=function(){return false};ImaSdkSettings.prototype.getFeatureFlags=function(){return{}};
ImaSdkSettings.VpaidMode={DISABLED:0,ENABLED:1,INSECURE:2};ImaSdkSettings.CompanionBackfillMode={ALWAYS:'always',ON_MASTER_AD:'on_master_ad'};
function AdDisplayContainer(){}AdDisplayContainer.prototype={initialize:noop,destroy:noop};
function AdsRequest(){}AdsRequest.prototype={setAdWillAutoPlay:noop,setAdWillPlayMuted:noop,setContinuousPlayback:noop};
function AdsRenderingSettings(){}
var AdEventType={AD_BREAK_READY:'adBreakReady',AD_BUFFERING:'adBuffering',AD_CAN_PLAY:'adCanPlay',AD_METADATA:'adMetadata',AD_PROGRESS:'adProgress',ALL_ADS_COMPLETED:'allAdsCompleted',CLICK:'click',COMPLETE:'complete',CONTENT_PAUSE_REQUESTED:'contentPauseRequested',CONTENT_RESUME_REQUESTED:'contentResumeRequested',DURATION_CHANGE:'durationChange',FIRST_QUARTILE:'firstQuartile',IMPRESSION:'impression',INTERACTION:'interaction',LINEAR_CHANGED:'linearChanged',LOADED:'loaded',LOG:'log',MIDPOINT:'midpoint',PAUSED:'pause',RESUMED:'resume',SKIPPABLE_STATE_CHANGED:'skippableStateChanged',SKIPPED:'skip',STARTED:'start',THIRD_QUARTILE:'thirdQuartile',USER_CLOSE:'userClose',VIDEO_CLICKED:'videoClicked',VIDEO_ICON_CLICKED:'videoIconClicked',VOLUME_CHANGED:'volumeChange',VOLUME_MUTED:'mute'};
function AdEvent(t){this.type=t}AdEvent.prototype={getAd:function(){return null},getAdData:function(){return{}}};AdEvent.Type=AdEventType;
function AdsManagerLoadedEvent(){this.type='adsManagerLoaded'}AdsManagerLoadedEvent.prototype={getAdsManager:function(){var m=new E();['init','start','stop','pause','resume','resize','setVolume','skip','discardAdBreak','updateAdsRenderingSettings','destroy','focus','clicked','collapse','expand','configureAdsManager'].forEach(function(n){m[n]=noop});
 m.start=function(){m._fire('contentResumeRequested',new AdEvent('contentResumeRequested'));m._fire('allAdsCompleted',new AdEvent('allAdsCompleted'))};
 m.getCuePoints=function(){return[]};m.getRemainingTime=function(){return 0};m.getVolume=function(){return 1};m.isCustomPlaybackUsed=function(){return false};m.isCustomClickTrackingUsed=function(){return false};m.getAdSkippableState=function(){return false};return m},getUserRequestContext:function(){return{}}};
AdsManagerLoadedEvent.Type={ADS_MANAGER_LOADED:'adsManagerLoaded'};
var ima={__bz:1,VERSION:'3.600.0',AdDisplayContainer:AdDisplayContainer,AdError:AdError,AdErrorEvent:AdErrorEvent,AdEvent:AdEvent,AdsLoader:AdsLoader,AdsManagerLoadedEvent:AdsManagerLoadedEvent,
 AdsRenderingSettings:AdsRenderingSettings,AdsRequest:AdsRequest,ImaSdkSettings:ImaSdkSettings,settings:new ImaSdkSettings(),
 ViewMode:{NORMAL:'normal',FULLSCREEN:'fullscreen'},UiElements:{AD_ATTRIBUTION:'adAttribution',COUNTDOWN:'countdown'},OmidAccessMode:{LIMITED:'limited',DOMAIN:'domain',FULL:'full'},OmidVerificationVendor:{},
 CompanionAdSelectionSettings:function(){},UniversalAdIdInfo:function(){},StreamType:{},dai:{api:{}}};
ima.CompanionAdSelectionSettings.CreativeType={ALL:'All',FLASH:'Flash',IMAGE:'Image'};ima.CompanionAdSelectionSettings.ResourceType={ALL:'All',HTML:'Html',IFRAME:'IFrame',STATIC:'Static'};ima.CompanionAdSelectionSettings.SizeCriteria={IGNORE:'IgnoreSize',SELECT_EXACT_MATCH:'SelectExactMatch',SELECT_NEAR_MATCH:'SelectNearMatch'};
W.google=W.google||{};W.google.ima=ima;
})();
